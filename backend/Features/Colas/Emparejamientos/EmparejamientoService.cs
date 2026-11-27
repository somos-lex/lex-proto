using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas.Sanciones;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Features.Colas.Emparejamientos;

public class EmparejamientoService : IEmparejamientoService
{
    // Misma red de seguridad que EntradaService: si el bloqueo del canal fallara o se
    // omitiera por un bug, estos dos indices unicos parciales (ver especificacion de
    // emparejamiento) son la garantia de que una entrada no queda en dos emparejamientos
    // vivos a la vez.
    private const string IndiceEmparejamientoEntradaEstudiante = "ux_emparejamiento_entrada_estudiante_vivo";
    private const string IndiceEmparejamientoEntradaPaciente = "ux_emparejamiento_entrada_paciente_vivo";

    private readonly AppDbContext _db;
    private readonly IReloj _reloj;
    private readonly ColasOptions _opciones;
    private readonly IPlantonService _plantones;
    private readonly IProcesadorCanal _procesador;

    public EmparejamientoService(
        AppDbContext db,
        IReloj reloj,
        IOptions<ColasOptions> opciones,
        IPlantonService plantones,
        IProcesadorCanal procesador)
    {
        _db = db;
        _reloj = reloj;
        _opciones = opciones.Value;
        _plantones = plantones;
        _procesador = procesador;
    }

    // --- Consulta ------------------------------------------------------------------

    public async Task<IReadOnlyList<EmparejamientoResponse>> ListarMiasAsync(int usuarioId)
    {
        var canalesConVivos = await _db.Emparejamientos
            .Where(e => e.Estado == EstadoEmparejamiento.PendienteAceptacion || e.Estado == EstadoEmparejamiento.Confirmado)
            .Where(e => e.EntradaEstudiante.EstudianteId == usuarioId || e.EntradaPaciente.ClienteId == usuarioId)
            .Select(e => e.EntradaEstudiante.CanalId)
            .Distinct()
            .ToListAsync();

        foreach (var canalId in canalesConVivos)
            await ResolverVencimientosCanalAsync(canalId);

        var emparejamientos = await ConDatos(_db.Emparejamientos.AsNoTracking())
            .Where(e => e.EntradaEstudiante.EstudianteId == usuarioId || e.EntradaPaciente.ClienteId == usuarioId)
            .OrderByDescending(e => e.FechaPropuesta)
            .ToListAsync();

        return emparejamientos.Select(e => ToResponse(e, usuarioId)).ToList();
    }

    // Toma el bloqueo y corre el procesador del canal (vencimientos + rematching), para que
    // una lectura nunca muestre como vivo algo que ya cayo (emparejamiento/index.md, punto 4).
    private async Task ResolverVencimientosCanalAsync(int canalId)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await BloqueoCanal.TomarAsync(_db, canalId);
            await _procesador.ProcesarAsync(_db, canalId);
            await GuardarCambiosAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // --- Aceptar ---------------------------------------------------------------------

    public async Task<EmparejamientoResponse> AceptarAsync(int usuarioId, int idEmparejamiento)
    {
        var canalId = await CanalDePropioAsync(usuarioId, idEmparejamiento);
        var ahora = Ahora();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await BloqueoCanal.TomarAsync(_db, canalId);
            await _procesador.ProcesarAsync(_db, canalId);

            var emp = await CargarTrackeadoAsync(idEmparejamiento);

            if (emp.Estado == EstadoEmparejamiento.Caido)
                throw new BadRequestException(MensajeCaido(emp));
            if (emp.Estado != EstadoEmparejamiento.PendienteAceptacion)
                throw new BadRequestException($"No se puede aceptar un emparejamiento {emp.Estado}.");

            var soyEstudiante = emp.EntradaEstudiante.EstudianteId == usuarioId;
            if (soyEstudiante)
                emp.AceptadoEstudianteEn ??= ahora;
            else
                emp.AceptadoPacienteEn ??= ahora;

            // Cuando aceptaron las dos partes: confirma, crea la practica y la inscripcion
            // en este mismo (unico) SaveChanges.
            if (emp.AceptadoEstudianteEn is not null && emp.AceptadoPacienteEn is not null)
                Confirmar(emp, ahora);

            await GuardarCambiosAsync();
            await tx.CommitAsync();

            return ToResponse(emp, usuarioId);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private void Confirmar(Emparejamiento emp, DateTime ahora)
    {
        var entradaEstudiante = emp.EntradaEstudiante;
        var entradaPaciente = emp.EntradaPaciente;
        var canal = entradaEstudiante.Canal;

        var practica = new PracticaClinica
        {
            EstudianteId = entradaEstudiante.EstudianteId!.Value,
            MateriaId = canal.MateriaId,
            FechaHoraInicio = emp.FechaHoraPropuesta,
            DuracionMinutos = canal.DuracionMinutos,
            Lugar = entradaEstudiante.Lugar!,
            TipoPacienteRequerido = canal.TipoPaciente,
            RequisitosPrevios = canal.RequisitosPrevios,
            Estado = EstadoPracticaClinica.Cubierta,
            FechaCreacion = ahora,
            EmparejamientoId = emp.Id
        };
        _db.PracticasClinicas.Add(practica);

        // El paciente acepta en esta etapa lo que ya acepto al anotarse (confirmaciones-
        // sanciones): se usa el timestamp de la entrada, no "ahora".
        var inscripcion = new InscripcionPractica
        {
            PracticaClinica = practica,
            ClienteId = entradaPaciente.ClienteId!.Value,
            PacienteId = entradaPaciente.PacienteId!.Value,
            Estado = EstadoInscripcionPractica.Inscripta,
            RequisitosAceptados = true,
            FechaAceptacionRequisitos = entradaPaciente.FechaAceptacionRequisitos ?? ahora,
            FechaInscripcion = ahora
        };
        _db.InscripcionesPractica.Add(inscripcion);

        emp.Estado = EstadoEmparejamiento.Confirmado;
        emp.ReconfirmarHasta = emp.FechaHoraPropuesta.AddHours(-_opciones.ReconfirmacionHastaHorasAntes);
        // PracticaClinicaId todavia no se conoce (practica es nueva): se fija via la
        // navegacion, EF la resuelve en el mismo SaveChanges una vez insertada.
        emp.PracticaClinica = practica;

        entradaEstudiante.Estado = EstadoEntradaCola.Emparejada;
        entradaPaciente.Estado = EstadoEntradaCola.Emparejada;
    }

    // --- Rechazar --------------------------------------------------------------------

    public async Task<EmparejamientoResponse> RechazarAsync(int usuarioId, int idEmparejamiento)
    {
        var canalId = await CanalDePropioAsync(usuarioId, idEmparejamiento);
        var ahora = Ahora();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await BloqueoCanal.TomarAsync(_db, canalId);
            await _procesador.ProcesarAsync(_db, canalId);

            var emp = await CargarTrackeadoAsync(idEmparejamiento);

            if (emp.Estado == EstadoEmparejamiento.Caido)
                throw new BadRequestException(MensajeCaido(emp));
            if (emp.Estado != EstadoEmparejamiento.PendienteAceptacion)
                throw new BadRequestException(
                    $"No se puede rechazar un emparejamiento {emp.Estado}: ya fue confirmado por las dos partes.");

            var soyEstudiante = emp.EntradaEstudiante.EstudianteId == usuarioId;
            var parteResponsable = soyEstudiante ? ParteResponsableCaida.Estudiante : ParteResponsableCaida.Paciente;

            await CaidaEmparejamiento.AplicarAsync(
                _db, _plantones, emp, MotivoCaidaEmparejamiento.Rechazado, parteResponsable, ahora);

            // Quien no rechazo volvio a Esperando: puede emparejarse de nuevo ya mismo.
            await _procesador.ProcesarAsync(_db, canalId);

            await GuardarCambiosAsync();
            await tx.CommitAsync();

            return ToResponse(emp, usuarioId);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // --- Reconfirmar -------------------------------------------------------------------

    public async Task<EmparejamientoResponse> ReconfirmarAsync(int usuarioId, int idEmparejamiento)
    {
        var canalId = await CanalDePropioAsync(usuarioId, idEmparejamiento);
        var ahora = Ahora();

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await BloqueoCanal.TomarAsync(_db, canalId);
            await _procesador.ProcesarAsync(_db, canalId);

            var emp = await CargarTrackeadoAsync(idEmparejamiento);

            if (emp.Estado == EstadoEmparejamiento.Caido)
                throw new BadRequestException(MensajeCaido(emp));
            if (emp.Estado != EstadoEmparejamiento.Confirmado)
                throw new BadRequestException(
                    $"No se puede reconfirmar un emparejamiento {emp.Estado}: todavía no fue aceptado por las dos partes.");

            var soyEstudiante = emp.EntradaEstudiante.EstudianteId == usuarioId;
            if (soyEstudiante)
                emp.ReconfirmadoEstudianteEn ??= ahora;
            else
                emp.ReconfirmadoPacienteEn ??= ahora;

            await GuardarCambiosAsync();
            await tx.CommitAsync();

            return ToResponse(emp, usuarioId);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // --- Caida (reutilizable) ----------------------------------------------------------

    public async Task<EmparejamientoResponse?> CaerAsync(
        int idEmparejamiento, MotivoCaidaEmparejamiento motivo, ParteResponsableCaida parteResponsable)
    {
        var ahora = Ahora();
        var canalId = await _db.Emparejamientos.AsNoTracking()
            .Where(e => e.Id == idEmparejamiento)
            .Select(e => (int?)e.EntradaEstudiante.CanalId)
            .FirstOrDefaultAsync()
            ?? throw new NotFoundException($"No existe el emparejamiento {idEmparejamiento}.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await BloqueoCanal.TomarAsync(_db, canalId);
            await _procesador.ProcesarAsync(_db, canalId);

            var emp = await CargarTrackeadoAsync(idEmparejamiento);

            // Ya cayo por otro camino (vencimiento resuelto recien arriba, u otra llamada
            // anterior): nada que hacer, idempotente.
            if (emp.Estado is not (EstadoEmparejamiento.PendienteAceptacion or EstadoEmparejamiento.Confirmado))
            {
                await tx.CommitAsync();
                return null;
            }

            await CaidaEmparejamiento.AplicarAsync(_db, _plantones, emp, motivo, parteResponsable, ahora);
            await _procesador.ProcesarAsync(_db, canalId);

            await GuardarCambiosAsync();
            await tx.CommitAsync();

            var usuarioDeReferencia = emp.EntradaEstudiante.EstudianteId!.Value;
            return ToResponse(emp, usuarioDeReferencia);
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // --- Helpers --------------------------------------------------------------------

    private static string MensajeCaido(Emparejamiento emp) => emp.MotivoCaida switch
    {
        MotivoCaidaEmparejamiento.NoAceptado => "Esta propuesta ya venció: nadie la aceptó a tiempo.",
        MotivoCaidaEmparejamiento.NoReconfirmo => "Este turno cayó: no se reconfirmó antes del plazo.",
        MotivoCaidaEmparejamiento.Rechazado => "Esta propuesta ya fue rechazada.",
        MotivoCaidaEmparejamiento.Cancelado => "Este turno fue cancelado.",
        MotivoCaidaEmparejamiento.CanceladoAnticipado => "Este turno fue cancelado.",
        _ => "Este emparejamiento ya cayó."
    };

    // Un emparejamiento ajeno responde 404 igual que uno inexistente. Devuelve el CanalId
    // para poder tomar el bloqueo antes de volver a leerlo ya trackeado.
    private async Task<int> CanalDePropioAsync(int usuarioId, int idEmparejamiento)
    {
        var datos = await _db.Emparejamientos.AsNoTracking()
            .Where(e => e.Id == idEmparejamiento)
            .Select(e => new
            {
                e.EntradaEstudiante.CanalId,
                e.EntradaEstudiante.EstudianteId,
                e.EntradaPaciente.ClienteId
            })
            .FirstOrDefaultAsync();

        if (datos is null || (datos.EstudianteId != usuarioId && datos.ClienteId != usuarioId))
            throw new NotFoundException($"No existe el emparejamiento {idEmparejamiento}.");

        return datos.CanalId;
    }

    private async Task<Emparejamiento> CargarTrackeadoAsync(int idEmparejamiento) =>
        await ConDatos(_db.Emparejamientos)
            .FirstOrDefaultAsync(e => e.Id == idEmparejamiento)
        ?? throw new NotFoundException($"No existe el emparejamiento {idEmparejamiento}.");

    private static IQueryable<Emparejamiento> ConDatos(IQueryable<Emparejamiento> query) =>
        query
            .Include(e => e.EntradaEstudiante).ThenInclude(en => en.Estudiante!).ThenInclude(p => p.Usuario)
            .Include(e => e.EntradaEstudiante).ThenInclude(en => en.Canal)
            .Include(e => e.EntradaPaciente).ThenInclude(en => en.Paciente)
            .AsSplitQuery();

    private static EmparejamientoResponse ToResponse(Emparejamiento e, int usuarioId)
    {
        var entradaEstudiante = e.EntradaEstudiante;
        var entradaPaciente = e.EntradaPaciente;
        var soyEstudiante = entradaEstudiante.EstudianteId == usuarioId;

        return new EmparejamientoResponse(
            e.Id,
            entradaEstudiante.CanalId,
            entradaEstudiante.Canal.Nombre,
            soyEstudiante ? LadoEntradaCola.Estudiante : LadoEntradaCola.Paciente,
            e.Estado,
            e.FechaHoraPropuesta,
            e.VenceAceptacionEn,
            soyEstudiante ? e.AceptadoEstudianteEn is not null : e.AceptadoPacienteEn is not null,
            soyEstudiante ? e.AceptadoPacienteEn is not null : e.AceptadoEstudianteEn is not null,
            e.ReconfirmarHasta,
            soyEstudiante ? e.ReconfirmadoEstudianteEn is not null : e.ReconfirmadoPacienteEn is not null,
            soyEstudiante ? e.ReconfirmadoPacienteEn is not null : e.ReconfirmadoEstudianteEn is not null,
            e.MotivoCaida,
            e.ParteResponsable,
            e.PracticaClinicaId,
            entradaEstudiante.Lugar!,
            entradaEstudiante.EstudianteId!.Value,
            entradaEstudiante.Estudiante!.Usuario.NombreCompleto,
            entradaPaciente.Paciente!.NombreCompleto);
    }

    private DateTime Ahora() => DateTime.SpecifyKind(_reloj.AhoraUtc, DateTimeKind.Utc);

    // Mismo criterio que EntradaService.GuardarCambiosAsync: unico punto donde esta
    // operacion llama SaveChanges, y el que traduce una violacion de los indices unicos de
    // emparejamiento vivo (la red de seguridad del motor) a un 400 claro en vez de un 500.
    private async Task GuardarCambiosAsync()
    {
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (
            ErroresPostgres.EsViolacionUnica(ex, IndiceEmparejamientoEntradaEstudiante) ||
            ErroresPostgres.EsViolacionUnica(ex, IndiceEmparejamientoEntradaPaciente))
        {
            throw new BadRequestException(
                "Uno de los dos ya quedó emparejado en otra propuesta mientras se procesaba esto. Probá de nuevo.");
        }
    }
}
