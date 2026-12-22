using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas.Sanciones;
using Lex.Api.Features.Diagnosticos;
using Lex.Api.Features.Materias;
using Lex.Api.Features.Servicios.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Features.Colas.Entradas;

// Alta, consulta y baja de entradas en la cola de un canal, de cualquiera de los dos lados.
// Todavia no empareja a nadie: el motor llega en el ticket 05 (IProcesadorCanal). Sin
// dinero: no inyecta PagoService, TrabajoService, TurnoService ni SesionService.
public class EntradaService : IEntradaService
{
    private const string IndiceEstudianteActiva = "ux_entrada_cola_estudiante_activa";
    private const string IndicePacienteActiva = "ux_entrada_cola_paciente_activa";

    // Garantias del motor de emparejamiento (ticket 05): el bloqueo del canal deberia
    // impedir siempre que una entrada termine en dos emparejamientos vivos a la vez. Estos
    // dos indices son la red de seguridad si de todos modos pasara (ver especificacion de
    // emparejamiento, "que cubre cada garantia").
    private const string IndiceEmparejamientoEntradaEstudiante = "ux_emparejamiento_entrada_estudiante_vivo";
    private const string IndiceEmparejamientoEntradaPaciente = "ux_emparejamiento_entrada_paciente_vivo";

    private readonly AppDbContext _db;
    private readonly IReloj _reloj;
    private readonly ColasOptions _opciones;
    private readonly IPlantonService _plantones;
    private readonly IServicioPublicacionValidator _validadorEstudiante;
    private readonly IMateriaHabilitadaValidator _validadorMateria;
    private readonly IProcesadorCanal _procesador;
    private readonly DiagnosticoOptions _diagnostico;

    public EntradaService(
        AppDbContext db,
        IReloj reloj,
        IOptions<ColasOptions> opciones,
        IPlantonService plantones,
        IServicioPublicacionValidator validadorEstudiante,
        IMateriaHabilitadaValidator validadorMateria,
        IProcesadorCanal procesador,
        IOptions<DiagnosticoOptions> diagnostico)
    {
        _db = db;
        _reloj = reloj;
        _opciones = opciones.Value;
        _plantones = plantones;
        _validadorEstudiante = validadorEstudiante;
        _validadorMateria = validadorMateria;
        _procesador = procesador;
        _diagnostico = diagnostico.Value;
    }

    // --- Anotarse ---------------------------------------------------------------

    public async Task<EntradaResponse> AnotarseEstudianteAsync(int estudianteId, int canalId, AnotarseEstudianteRequest request)
    {
        var ahora = Ahora();
        var canal = await ObtenerCanalParaAnotarseAsync(canalId);

        var estudiante = await _validadorEstudiante.ValidarEstudianteAsync(estudianteId);
        await _validadorMateria.ValidarAsync(estudiante, canal.MateriaId, "anotarte en el canal de");

        await ValidarSinSuspensionAsync(estudianteId, canalId);
        var franjas = ValidarFranjas(request.Franjas, canal.DuracionMinutos);

        var entrada = new EntradaCola
        {
            CanalId = canalId,
            Lado = LadoEntradaCola.Estudiante,
            EstudianteId = estudianteId,
            Estado = EstadoEntradaCola.Esperando,
            FechaIngreso = ahora,
            VenceEn = ahora.AddDays(_opciones.VigenciaEntradaDias),
            Lugar = request.Lugar.Trim(),
            Franjas = franjas
        };

        await GuardarNuevaEntradaAsync(
            entrada, canalId, IndiceEstudianteActiva,
            "Ya tenés una entrada activa en este canal. Cancelala o esperá a que se resuelva antes de anotarte de nuevo.");

        return await DetalleAsync(entrada.Id);
    }

    public async Task<EntradaResponse> AnotarsePacienteAsync(int clienteId, int canalId, AnotarsePacienteRequest request)
    {
        var ahora = Ahora();
        var canal = await ObtenerCanalParaAnotarseAsync(canalId);

        // Un paciente ajeno responde igual que uno inexistente (mismo criterio que InscripcionService).
        var paciente = await _db.Pacientes.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PacienteId && p.ClienteResponsableId == clienteId)
            ?? throw new NotFoundException($"No existe el paciente {request.PacienteId}.");

        if (paciente.Tipo != canal.TipoPaciente)
            throw new BadRequestException(
                $"Este canal requiere un paciente {canal.TipoPaciente} y '{paciente.NombreCompleto}' es {paciente.Tipo}.");

        if (!request.RequisitosAceptados)
            throw new BadRequestException("Tenés que aceptar los requisitos previos del canal para anotarte.");

        // Interruptor Diagnostico:ExigirDiagnostico (ODO-03, apagado): encendido, el paciente
        // necesita una derivacion EnCola a este canal, que sale de una clase de diagnostico.
        // Solo para personas: las clases de diagnostico no admiten animales.
        if (_diagnostico.ExigirDiagnostico && canal.TipoPaciente == TipoPaciente.Humano && !await _db.DerivacionesPaciente.AnyAsync(d =>
                d.PacienteId == paciente.Id && d.CanalId == canalId && d.Estado == EstadoDerivacion.EnCola))
            throw new BadRequestException("Primero tenés que pasar por una clase de diagnóstico.");

        await ValidarSinSuspensionAsync(clienteId, canalId);
        var franjas = ValidarFranjas(request.Franjas, canal.DuracionMinutos);

        var entrada = new EntradaCola
        {
            CanalId = canalId,
            Lado = LadoEntradaCola.Paciente,
            ClienteId = clienteId,
            PacienteId = paciente.Id,
            Estado = EstadoEntradaCola.Esperando,
            FechaIngreso = ahora,
            VenceEn = ahora.AddDays(_opciones.VigenciaEntradaDias),
            RequisitosAceptados = true,
            FechaAceptacionRequisitos = ahora,
            Franjas = franjas
        };

        await GuardarNuevaEntradaAsync(
            entrada, canalId, IndicePacienteActiva,
            "Ya tenés una entrada activa para este paciente en este canal. Cancelala o esperá a que se resuelva antes de anotarte de nuevo.");

        return await DetalleAsync(entrada.Id);
    }

    // Toma el bloqueo del canal, agrega la entrada (con sus franjas), engancha el motor de
    // emparejamiento y hace el unico SaveChanges de la operacion (via GuardarCambiosAsync).
    // La violacion unica (dos altas simultaneas del mismo estudiante/paciente en el canal)
    // se traduce a 400: el indice parcial del ticket 01 es la garantia, esto solo da el
    // mensaje claro.
    private async Task GuardarNuevaEntradaAsync(EntradaCola entrada, int canalId, string indiceUnico, string mensajeConflicto)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await BloqueoCanal.TomarAsync(_db, canalId);

            _db.EntradasCola.Add(entrada);
            await _procesador.ProcesarAsync(_db, canalId);
            await GuardarCambiosAsync(indiceUnico, mensajeConflicto);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // Unico punto donde esta operacion llama SaveChanges: el motor de emparejamiento
    // (IProcesadorCanal) nunca lo hace por su cuenta (ver comentario en ProcesadorCanal),
    // asi que esta es la unica oportunidad de traducir una violacion de indice unico a 400
    // en vez de dejar que escape como 500. indiceUnico/mensajeConflicto son los de la
    // entrada (ux_entrada_cola_*_activa); los de emparejamiento son siempre los mismos dos,
    // la red de seguridad del motor.
    private async Task GuardarCambiosAsync(string? indiceUnico = null, string? mensajeConflicto = null)
    {
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (indiceUnico is not null && ErroresPostgres.EsViolacionUnica(ex, indiceUnico))
        {
            throw new BadRequestException(mensajeConflicto!);
        }
        catch (DbUpdateException ex) when (
            ErroresPostgres.EsViolacionUnica(ex, IndiceEmparejamientoEntradaEstudiante) ||
            ErroresPostgres.EsViolacionUnica(ex, IndiceEmparejamientoEntradaPaciente))
        {
            throw new BadRequestException(
                "Uno de los dos ya quedó emparejado en otra propuesta mientras se procesaba esto. Probá de nuevo.");
        }
    }

    // --- Consultas ----------------------------------------------------------------

    // Las entradas del usuario como estudiante y/o como cliente, en cualquier canal. Resuelve
    // el vencimiento de las que corresponda antes de devolverlas (ver ResolverVencimiento).
    public async Task<IReadOnlyList<EntradaResponse>> ListarMiasAsync(int usuarioId)
    {
        var ahora = Ahora();
        var entradas = await ConDatos(_db.EntradasCola)
            .Where(e => e.EstudianteId == usuarioId || e.ClienteId == usuarioId)
            .ToListAsync();

        var cambios = false;
        foreach (var entrada in entradas)
            cambios |= ResolverVencimiento(entrada, ahora);

        if (cambios)
            await _db.SaveChangesAsync();

        return entradas
            .OrderByDescending(e => e.FechaIngreso)
            .Select(ToResponse)
            .ToList();
    }

    // --- Franjas, renovacion y cancelacion -----------------------------------------

    public async Task<EntradaResponse> ActualizarFranjasAsync(int usuarioId, int idEntrada, ActualizarFranjasRequest request)
    {
        var ahora = Ahora();
        var entrada = await BuscarPropiaAsync(usuarioId, idEntrada);
        await ResolverVencimientoYGuardarAsync(entrada, ahora);

        if (entrada.Estado != EstadoEntradaCola.Esperando)
            throw new BadRequestException(
                $"Solo se pueden editar las franjas de una entrada en Esperando (esta está {entrada.Estado}).");

        var nuevasFranjas = ValidarFranjas(request.Franjas, entrada.Canal.DuracionMinutos);

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await BloqueoCanal.TomarAsync(_db, entrada.CanalId);

            _db.FranjasEntrada.RemoveRange(entrada.Franjas);
            entrada.Franjas = nuevasFranjas;

            await _procesador.ProcesarAsync(_db, entrada.CanalId);
            await GuardarCambiosAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        return await DetalleAsync(idEntrada);
    }

    // Extiende VenceEn otros VigenciaEntradaDias desde ahora, sin tocar FechaIngreso: una
    // renovacion no le hace perder a nadie su lugar en el orden de espera.
    public async Task<EntradaResponse> RenovarAsync(int usuarioId, int idEntrada)
    {
        var ahora = Ahora();
        var entrada = await BuscarPropiaAsync(usuarioId, idEntrada);
        await ResolverVencimientoYGuardarAsync(entrada, ahora);

        if (entrada.Estado != EstadoEntradaCola.Esperando)
            throw new BadRequestException(
                $"Solo se puede renovar una entrada en Esperando (esta está {entrada.Estado}).");

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await BloqueoCanal.TomarAsync(_db, entrada.CanalId);

            entrada.VenceEn = ahora.AddDays(_opciones.VigenciaEntradaDias);

            await _procesador.ProcesarAsync(_db, entrada.CanalId);
            await GuardarCambiosAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        return await DetalleAsync(idEntrada);
    }

    // Solo se cancela una entrada Esperando: una EnPropuesta la resuelve el motor de
    // emparejamiento (ticket 05), no un cancelar directo del dueño.
    public async Task<EntradaResponse> CancelarAsync(int usuarioId, int idEntrada)
    {
        var ahora = Ahora();
        var entrada = await BuscarPropiaAsync(usuarioId, idEntrada);
        await ResolverVencimientoYGuardarAsync(entrada, ahora);

        if (entrada.Estado != EstadoEntradaCola.Esperando)
            throw new BadRequestException($"No se puede cancelar una entrada en estado {entrada.Estado}.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            await BloqueoCanal.TomarAsync(_db, entrada.CanalId);

            entrada.Estado = EstadoEntradaCola.Cancelada;

            await _procesador.ProcesarAsync(_db, entrada.CanalId);
            await GuardarCambiosAsync();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        return await DetalleAsync(idEntrada);
    }

    // --- Validaciones ---------------------------------------------------------------

    private async Task<CanalPractica> ObtenerCanalParaAnotarseAsync(int canalId)
    {
        var canal = await _db.CanalesPractica.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == canalId)
            ?? throw new NotFoundException($"No existe el canal {canalId}.");

        if (!canal.Activo)
            throw new BadRequestException($"El canal '{canal.Nombre}' no está activo: no admite anotaciones nuevas.");

        return canal;
    }

    private async Task ValidarSinSuspensionAsync(int usuarioId, int canalId)
    {
        var suspension = await _plantones.EstaSuspendidoAsync(usuarioId, canalId);
        if (suspension is not null)
            throw new BadRequestException(suspension.Mensaje);
    }

    // Al menos una, maximo 14, cada una de duracion >= la del canal y hora_fin > hora_inicio.
    private static List<FranjaEntrada> ValidarFranjas(IReadOnlyList<FranjaRequest> franjas, int duracionCanalMinutos)
    {
        if (franjas.Count == 0)
            throw new BadRequestException("Tenés que indicar al menos una franja horaria.");
        if (franjas.Count > 14)
            throw new BadRequestException("No podés cargar más de 14 franjas horarias.");

        var entidades = new List<FranjaEntrada>(franjas.Count);
        foreach (var franja in franjas)
        {
            if (franja.HoraFin <= franja.HoraInicio)
                throw new BadRequestException(
                    $"La franja {franja.DiaSemana} {franja.HoraInicio:HH\\:mm}-{franja.HoraFin:HH\\:mm} no es válida: " +
                    "la hora de fin tiene que ser posterior a la de inicio.");

            var duracionFranja = (int)(franja.HoraFin.ToTimeSpan() - franja.HoraInicio.ToTimeSpan()).TotalMinutes;
            if (duracionFranja < duracionCanalMinutos)
                throw new BadRequestException(
                    $"La franja {franja.DiaSemana} {franja.HoraInicio:HH\\:mm}-{franja.HoraFin:HH\\:mm} dura {duracionFranja} min: " +
                    $"este canal necesita franjas de al menos {duracionCanalMinutos} min.");

            entidades.Add(new FranjaEntrada
            {
                DiaSemana = franja.DiaSemana,
                HoraInicio = franja.HoraInicio,
                HoraFin = franja.HoraFin
            });
        }

        return entidades;
    }

    // Una entrada vencida (VenceEn pasado) no existe como estado propio: se resuelve a
    // Cancelada al leer (sin job programado), igual que PracticaClinica.Vencida pero
    // persistiendo el cambio, porque EstadoEntradaCola no tiene un valor "Vencida" propio.
    // Solo aplica a Esperando: una EnPropuesta ya esta en manos del motor de emparejamiento.
    private static bool ResolverVencimiento(EntradaCola entrada, DateTime ahora)
    {
        if (entrada.Estado != EstadoEntradaCola.Esperando || entrada.VenceEn > ahora)
            return false;

        entrada.Estado = EstadoEntradaCola.Cancelada;
        return true;
    }

    private async Task ResolverVencimientoYGuardarAsync(EntradaCola entrada, DateTime ahora)
    {
        if (ResolverVencimiento(entrada, ahora))
            await _db.SaveChangesAsync();
    }

    // Una entrada de otro dueño se responde 404 igual que una inexistente (mismo criterio que
    // el resto del repo para lo ajeno).
    private async Task<EntradaCola> BuscarPropiaAsync(int usuarioId, int idEntrada)
    {
        var entrada = await ConDatos(_db.EntradasCola)
            .FirstOrDefaultAsync(e => e.Id == idEntrada);

        if (entrada is null || !EsPropia(entrada, usuarioId))
            throw new NotFoundException($"No existe la entrada {idEntrada}.");

        return entrada;
    }

    private static bool EsPropia(EntradaCola entrada, int usuarioId) =>
        entrada.Lado == LadoEntradaCola.Estudiante ? entrada.EstudianteId == usuarioId : entrada.ClienteId == usuarioId;

    // --- Helpers ----------------------------------------------------------------------

    private DateTime Ahora() => DateTime.SpecifyKind(_reloj.AhoraUtc, DateTimeKind.Utc);

    private static IQueryable<EntradaCola> ConDatos(IQueryable<EntradaCola> query) =>
        query
            .Include(e => e.Canal)
            .Include(e => e.Paciente)
            .Include(e => e.Franjas)
            .AsSplitQuery();

    private async Task<EntradaResponse> DetalleAsync(int idEntrada)
    {
        var entrada = await ConDatos(_db.EntradasCola.AsNoTracking())
            .FirstAsync(e => e.Id == idEntrada);
        return ToResponse(entrada);
    }

    private static EntradaResponse ToResponse(EntradaCola e) => new(
        e.Id,
        e.CanalId,
        e.Canal.Nombre,
        e.Lado,
        e.Estado,
        e.FechaIngreso,
        e.VenceEn,
        e.Lugar,
        e.PacienteId,
        e.Paciente?.NombreCompleto,
        e.RequisitosAceptados,
        e.FechaAceptacionRequisitos,
        e.Franjas
            .OrderBy(f => f.DiaSemana).ThenBy(f => f.HoraInicio)
            .Select(f => new FranjaResponse(f.Id, f.DiaSemana, f.HoraInicio, f.HoraFin))
            .ToList());
}
