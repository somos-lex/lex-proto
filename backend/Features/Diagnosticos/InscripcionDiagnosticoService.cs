using System.Globalization;
using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Features.Diagnosticos;

// Inscripciones a clases de diagnostico, del lado del cliente (ODO-02). El cupo se decide con
// la clase bloqueada (BloqueoClaseDiagnostico): dos personas a la vez por el ultimo lugar no
// lo pasan, una entra y la otra queda en espera. Lo ajeno da 404.
public class InscripcionDiagnosticoService : IInscripcionDiagnosticoService
{
    private const string IndicePacienteActivo = "ux_inscripcion_diagnostico_paciente_activa";
    private const string YaAnotado = "Este paciente ya está anotado en otra clase de diagnóstico.";

    private readonly AppDbContext _db;
    private readonly IReloj _reloj;
    private readonly DiagnosticoOptions _opciones;

    public InscripcionDiagnosticoService(AppDbContext db, IReloj reloj, IOptions<DiagnosticoOptions> opciones)
    {
        _db = db;
        _reloj = reloj;
        _opciones = opciones.Value;
    }

    // --- Anotarse ----------------------------------------------------------------------

    public async Task<InscripcionDiagnosticoResponse> InscribirAsync(int clienteId, int claseId, InscribirDiagnosticoRequest request)
    {
        var pacienteId = request.PacienteId!.Value;

        var paciente = await _db.Pacientes.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == pacienteId && p.ClienteResponsableId == clienteId)
            ?? throw new NotFoundException($"No existe el paciente {pacienteId}.");

        var inscripcionId = 0;
        await ResolutorDiagnostico.EnTransaccionConBloqueoAsync(_db, claseId, async () =>
        {
            // "Ahora" se lee ya con la clase bloqueada: asi el orden de FechaInscripcion es el
            // orden real de llegada al cupo, y la espera sube en ese orden.
            var ahora = _reloj.AhoraUtc;
            var clase = await ResolutorDiagnostico.CargarConInscripcionesAsync(_db, claseId);
            ReglasDiagnostico.Resolver(clase, ahora, _opciones);

            if (clase.Estado == EstadoClaseDiagnostico.Cancelada)
                throw new BadRequestException("Esta clase fue cancelada.");
            if (clase.Estado == EstadoClaseDiagnostico.Realizada || ReglasDiagnostico.Empezo(clase, ahora))
                throw new BadRequestException("La clase ya empezó: no se puede anotar a nadie.");
            if (ahora < clase.InscripcionDesde || ahora > clase.InscripcionHasta)
                throw new BadRequestException(
                    $"La inscripción a esta clase abre el {FechaHora(clase.InscripcionDesde)} y cierra el {FechaHora(clase.InscripcionHasta)}.");
            if (paciente.Tipo != TipoPaciente.Humano)
                throw new BadRequestException(ReglasDiagnostico.SoloPersonas(clase.Carrera.Nombre));

            if (await TieneInscripcionActivaAsync(pacienteId))
                throw new BadRequestException(YaAnotado);
            await ValidarBloqueoPorAusenciasAsync(pacienteId, ahora);

            var ocupados = clase.Inscripciones.Count(i => ReglasDiagnostico.OcupaLugar(i.Estado));
            var inscripcion = new InscripcionDiagnostico
            {
                ClaseDiagnosticoId = clase.Id,
                PacienteId = pacienteId,
                ClienteId = clienteId,
                Estado = ocupados < clase.Cupo
                    ? ReglasDiagnostico.EstadoAlEntrarAlCupo(clase, ahora, _opciones)
                    : EstadoInscripcionDiagnostico.EnEspera,
                FechaInscripcion = ahora
            };
            clase.Inscripciones.Add(inscripcion);

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ErroresPostgres.EsViolacionUnica(ex, IndicePacienteActivo))
            {
                // El mismo paciente anotandose a la vez en otra clase: lo frena el indice unico.
                throw new BadRequestException(YaAnotado);
            }

            inscripcionId = inscripcion.Id;
        });

        return (await ProyectarAsync(_db.InscripcionesDiagnostico.Where(i => i.Id == inscripcionId))).Single();
    }

    // --- Mis inscripciones -------------------------------------------------------------

    // Todas, tambien las canceladas y las de clases pasadas. Primero las proximas (de la mas
    // cercana a la mas lejana) y despues las pasadas (de la mas reciente a la mas vieja).
    public async Task<IReadOnlyList<InscripcionDiagnosticoResponse>> ListarMiasAsync(int clienteId)
    {
        var ahora = _reloj.AhoraUtc;
        await ResolutorDiagnostico.ResolverPendientesAsync(_db, ahora, _opciones,
            c => c.Inscripciones.Any(i => i.ClienteId == clienteId));

        var mias = await ProyectarAsync(_db.InscripcionesDiagnostico.Where(i => i.ClienteId == clienteId));
        return mias
            .OrderBy(i => i.FechaHoraInicio > ahora ? 0 : 1)
            .ThenBy(i => i.FechaHoraInicio > ahora ? i.FechaHoraInicio.Ticks : -i.FechaHoraInicio.Ticks)
            .ThenBy(i => i.Id)
            .ToList();
    }

    // --- Confirmar ---------------------------------------------------------------------

    // Una sola confirmacion, entre 72 y 24 horas antes de la clase. Confirmar algo ya
    // confirmado devuelve la inscripcion sin error (un doble toque o un reintento no falla).
    public async Task<InscripcionDiagnosticoResponse> ConfirmarAsync(int clienteId, int inscripcionId)
    {
        var claseId = await ClaseDePropiaAsync(clienteId, inscripcionId);

        await ResolutorDiagnostico.EnTransaccionConBloqueoAsync(_db, claseId, async () =>
        {
            var ahora = _reloj.AhoraUtc;
            var clase = await ResolutorDiagnostico.CargarConInscripcionesAsync(_db, claseId);
            var cambio = ReglasDiagnostico.Resolver(clase, ahora, _opciones);
            var inscripcion = clase.Inscripciones.Single(i => i.Id == inscripcionId);

            switch (inscripcion.Estado)
            {
                case EstadoInscripcionDiagnostico.Confirmada:
                    break;
                case EstadoInscripcionDiagnostico.EnEspera:
                    throw new BadRequestException(
                        "Todavía estás en lista de espera: vas a poder confirmar cuando se libere un lugar.");
                case EstadoInscripcionDiagnostico.Cancelada:
                    // Si se cancelo recien al resolver, se guarda igual antes de avisar.
                    if (cambio)
                        await _db.SaveChangesAsync();
                    throw new BadRequestException(inscripcion.MotivoCancelacion == MotivoCancelacionInscripcion.NoConfirmo
                        ? "No confirmaste a tiempo: la inscripción se canceló."
                        : "Esta inscripción ya está cancelada.");
                case EstadoInscripcionDiagnostico.Asistio:
                case EstadoInscripcionDiagnostico.Ausente:
                    throw new BadRequestException("Esta inscripción ya tiene la asistencia registrada.");
                case EstadoInscripcionDiagnostico.Inscripta:
                    var desde = ReglasDiagnostico.ConfirmacionDesde(clase, _opciones);
                    var hasta = ReglasDiagnostico.ConfirmacionHasta(clase, _opciones);
                    if (ahora < desde || ahora >= hasta)
                        throw new BadRequestException($"Podés confirmar entre el {FechaHora(desde)} y el {FechaHora(hasta)}.");
                    inscripcion.Estado = EstadoInscripcionDiagnostico.Confirmada;
                    inscripcion.FechaConfirmacion = ahora;
                    cambio = true;
                    break;
            }

            if (cambio)
                await _db.SaveChangesAsync();
        });

        return (await ProyectarAsync(_db.InscripcionesDiagnostico.Where(i => i.Id == inscripcionId))).Single();
    }

    // --- Cancelar (baja del paciente) ----------------------------------------------------

    // Hasta la hora de inicio y sin sancion. No se borra: queda Cancelada (PorElPaciente) como
    // historial, y si ocupaba lugar sube la primera de la espera.
    public async Task CancelarAsync(int clienteId, int inscripcionId)
    {
        var claseId = await ClaseDePropiaAsync(clienteId, inscripcionId);

        await ResolutorDiagnostico.EnTransaccionConBloqueoAsync(_db, claseId, async () =>
        {
            var ahora = _reloj.AhoraUtc;
            var clase = await ResolutorDiagnostico.CargarConInscripcionesAsync(_db, claseId);
            var cambio = ReglasDiagnostico.Resolver(clase, ahora, _opciones);
            var inscripcion = clase.Inscripciones.Single(i => i.Id == inscripcionId);

            string? error = inscripcion.Estado switch
            {
                EstadoInscripcionDiagnostico.Cancelada => "Esta inscripción ya está cancelada.",
                EstadoInscripcionDiagnostico.Asistio or EstadoInscripcionDiagnostico.Ausente =>
                    "Esta inscripción ya no se puede cancelar: la asistencia ya está registrada.",
                _ when ReglasDiagnostico.Empezo(clase, ahora) => "La clase ya empezó: no podés cancelar la inscripción.",
                _ => null
            };
            if (error is not null)
            {
                if (cambio)
                    await _db.SaveChangesAsync();
                throw new BadRequestException(error);
            }

            inscripcion.Estado = EstadoInscripcionDiagnostico.Cancelada;
            inscripcion.MotivoCancelacion = MotivoCancelacionInscripcion.PorElPaciente;
            ReglasDiagnostico.LlenarCupo(clase, ahora, _opciones);
            await _db.SaveChangesAsync();
        });
    }

    // --- Internos ----------------------------------------------------------------------

    // La clase de una inscripcion del cliente; lo ajeno o inexistente da 404.
    private async Task<int> ClaseDePropiaAsync(int clienteId, int inscripcionId) =>
        await _db.InscripcionesDiagnostico
            .Where(i => i.Id == inscripcionId && i.ClienteId == clienteId)
            .Select(i => (int?)i.ClaseDiagnosticoId)
            .FirstOrDefaultAsync()
        ?? throw new NotFoundException("No existe la inscripción.");

    private Task<bool> TieneInscripcionActivaAsync(int pacienteId) =>
        _db.InscripcionesDiagnostico.AnyAsync(i => i.PacienteId == pacienteId
            && (i.Estado == EstadoInscripcionDiagnostico.Inscripta
                || i.Estado == EstadoInscripcionDiagnostico.EnEspera
                || i.Estado == EstadoInscripcionDiagnostico.Confirmada));

    // AusenciasParaBloquear ausencias del paciente en los ultimos VentanaAusenciasDias lo
    // bloquean DuracionBloqueoDias, contados desde la ultima. La fecha de una ausencia es la
    // de su clase. Rige siempre (sin interruptor).
    private async Task ValidarBloqueoPorAusenciasAsync(int pacienteId, DateTime ahora)
    {
        var desde = ahora.AddDays(-_opciones.VentanaAusenciasDias);
        var ausencias = await _db.InscripcionesDiagnostico.AsNoTracking()
            .Where(i => i.PacienteId == pacienteId
                && i.Estado == EstadoInscripcionDiagnostico.Ausente
                && i.Clase.FechaHoraInicio >= desde)
            .Select(i => i.Clase.FechaHoraInicio)
            .ToListAsync();

        if (ausencias.Count < _opciones.AusenciasParaBloquear)
            return;

        var hasta = ausencias.Max().AddDays(_opciones.DuracionBloqueoDias);
        if (ahora < hasta)
            throw new BadRequestException(
                $"No podés anotar a este paciente hasta el {Fecha(hasta)} porque faltó a {_opciones.AusenciasParaBloquear} clases de diagnóstico.");
    }

    private async Task<List<InscripcionDiagnosticoResponse>> ProyectarAsync(IQueryable<InscripcionDiagnostico> query)
    {
        var filas = await query.AsNoTracking()
            .Select(i => new
            {
                i.Id,
                i.ClaseDiagnosticoId,
                i.Clase.Titulo,
                i.Clase.FechaHoraInicio,
                i.Clase.Lugar,
                i.PacienteId,
                i.Paciente.NombreCompleto,
                i.Estado,
                i.MotivoCancelacion,
                // 1 = la proxima en subir: las de la espera que llegaron antes, mas una.
                Posicion = i.Estado == EstadoInscripcionDiagnostico.EnEspera
                    ? (int?)(i.Clase.Inscripciones.Count(o =>
                        o.Estado == EstadoInscripcionDiagnostico.EnEspera
                        && (o.FechaInscripcion < i.FechaInscripcion
                            || (o.FechaInscripcion == i.FechaInscripcion && o.Id < i.Id))) + 1)
                    : null
            })
            .ToListAsync();

        return filas.Select(f => new InscripcionDiagnosticoResponse(
            f.Id, f.ClaseDiagnosticoId, f.Titulo, f.FechaHoraInicio, f.Lugar, f.PacienteId, f.NombreCompleto,
            f.Estado,
            f.FechaHoraInicio.AddHours(-_opciones.ConfirmacionDesdeHorasAntes),
            f.FechaHoraInicio.AddHours(-_opciones.ConfirmacionHastaHorasAntes),
            f.Posicion, f.MotivoCancelacion)).ToList();
    }

    // Fechas de los mensajes, en hora de Argentina.
    private static string Fecha(DateTime utc) =>
        HorarioArgentina.AHoraLocal(utc).ToString("d/M", CultureInfo.InvariantCulture);

    private static string FechaHora(DateTime utc) =>
        HorarioArgentina.AHoraLocal(utc).ToString("d/M HH:mm", CultureInfo.InvariantCulture);
}
