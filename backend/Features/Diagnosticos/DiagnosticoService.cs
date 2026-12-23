using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Features.Diagnosticos;

// Clases de diagnostico (ODO-02): las publica y gestiona la facultad (Admin o AdminFacultad)
// y cualquiera las ve, con solo cantidades. Nada se borra: una clase cancelada queda
// Cancelada, con sus inscripciones Canceladas (ClaseCancelada) como historial.
public class DiagnosticoService : IDiagnosticoService
{
    private readonly AppDbContext _db;
    private readonly IReloj _reloj;
    private readonly DiagnosticoOptions _opciones;

    public DiagnosticoService(AppDbContext db, IReloj reloj, IOptions<DiagnosticoOptions> opciones)
    {
        _db = db;
        _reloj = reloj;
        _opciones = opciones.Value;
    }

    // --- Lectura -----------------------------------------------------------------------

    public async Task<IReadOnlyList<DiagnosticoResponse>> ListarAsync(int? carreraId, bool incluirTodas)
    {
        var ahora = _reloj.AhoraUtc;
        await ResolutorDiagnostico.ResolverPendientesAsync(_db, ahora, _opciones);

        var query = _db.ClasesDiagnostico.AsNoTracking();
        if (!incluirTodas)
            query = query.Where(c => c.Estado == EstadoClaseDiagnostico.Publicada && c.FechaHoraInicio > ahora);
        if (carreraId is int carrera)
            query = query.Where(c => c.CarreraId == carrera);

        var filas = await Proyectar(query.OrderBy(c => c.FechaHoraInicio).ThenBy(c => c.Id)).ToListAsync();
        return filas.Select(f => ARespuesta(f, ahora)).ToList();
    }

    // Cualquier estado (Publicada, Realizada o Cancelada), aunque ya haya empezado: el
    // listado publico es el que filtra, el detalle no.
    public async Task<DiagnosticoResponse> ObtenerAsync(int id)
    {
        var ahora = _reloj.AhoraUtc;
        await ResolutorDiagnostico.ResolverPendientesAsync(_db, ahora, _opciones, c => c.Id == id);
        return await ObtenerSinResolverAsync(id, ahora);
    }

    public async Task<IReadOnlyList<InscriptoClaseResponse>> ListarInscriptosAsync(int id)
    {
        var ahora = _reloj.AhoraUtc;
        if (!await _db.ClasesDiagnostico.AnyAsync(c => c.Id == id))
            throw new NotFoundException(ResolutorDiagnostico.NoExisteClase);
        await ResolutorDiagnostico.ResolverPendientesAsync(_db, ahora, _opciones, c => c.Id == id);

        var filas = await _db.InscripcionesDiagnostico.AsNoTracking()
            .Where(i => i.ClaseDiagnosticoId == id)
            .Select(i => new
            {
                i.Id,
                i.Estado,
                i.Paciente.NombreCompleto,
                i.Paciente.Dni,
                i.Cliente.Usuario.Telefono,
                i.FechaInscripcion
            })
            .ToListAsync();

        // Primero las que ocupan lugar, despues la espera en orden y al final las canceladas;
        // dentro de cada grupo, por fecha de inscripcion.
        return filas
            .OrderBy(f => ReglasDiagnostico.OcupaLugar(f.Estado) ? 0 : f.Estado == EstadoInscripcionDiagnostico.EnEspera ? 1 : 2)
            .ThenBy(f => f.FechaInscripcion).ThenBy(f => f.Id)
            .Select(f => new InscriptoClaseResponse(f.Id, f.Estado, f.NombreCompleto, f.Dni, f.Telefono, f.FechaInscripcion))
            .ToList();
    }

    // --- Alta y edicion ----------------------------------------------------------------

    public async Task<DiagnosticoResponse> CrearAsync(int usuarioId, GuardarDiagnosticoRequest request)
    {
        var ahora = _reloj.AhoraUtc;
        var datos = await ValidarAsync(request, ahora);

        var clase = new ClaseDiagnostico
        {
            CreadaPorUsuarioId = usuarioId,
            FechaCreacion = ahora,
            Estado = EstadoClaseDiagnostico.Publicada
        };
        Aplicar(clase, datos);
        _db.ClasesDiagnostico.Add(clase);
        await _db.SaveChangesAsync();

        return await ObtenerSinResolverAsync(clase.Id, ahora);
    }

    // Solo una clase Publicada que no empezo. La carrera no cambia si ya hay inscripciones,
    // y el cupo no baja de los lugares ocupados. Si el cupo sube, la espera sube sola.
    public async Task<DiagnosticoResponse> ActualizarAsync(int id, GuardarDiagnosticoRequest request)
    {
        var ahora = _reloj.AhoraUtc;

        await ResolutorDiagnostico.EnTransaccionConBloqueoAsync(_db, id, async () =>
        {
            var clase = await ResolutorDiagnostico.CargarConInscripcionesAsync(_db, id);
            ReglasDiagnostico.Resolver(clase, ahora, _opciones);

            if (clase.Estado == EstadoClaseDiagnostico.Cancelada)
                throw new BadRequestException("Esta clase fue cancelada: ya no se puede editar.");
            if (clase.Estado == EstadoClaseDiagnostico.Realizada || ReglasDiagnostico.Empezo(clase, ahora))
                throw new BadRequestException("La clase ya empezó: ya no se puede editar.");

            var datos = await ValidarAsync(request, ahora);

            if (datos.CarreraId != clase.CarreraId && clase.Inscripciones.Count > 0)
                throw new BadRequestException("No podés cambiar la carrera de una clase que ya tiene inscripciones.");

            var ocupados = clase.Inscripciones.Count(i => ReglasDiagnostico.OcupaLugar(i.Estado));
            if (datos.Cupo < ocupados)
                throw new BadRequestException(
                    $"No podés bajar el cupo a menos de {ocupados}, que son los lugares ocupados.");

            Aplicar(clase, datos);
            ReglasDiagnostico.LlenarCupo(clase, ahora, _opciones);
            await _db.SaveChangesAsync();
        });

        return await ObtenerSinResolverAsync(id, ahora);
    }

    // --- Cancelar ----------------------------------------------------------------------

    // Antes de que empiece. Pasa todas las inscripciones activas a Cancelada (ClaseCancelada)
    // y no genera sancion para nadie.
    public async Task CancelarAsync(int id)
    {
        var ahora = _reloj.AhoraUtc;

        await ResolutorDiagnostico.EnTransaccionConBloqueoAsync(_db, id, async () =>
        {
            var clase = await ResolutorDiagnostico.CargarConInscripcionesAsync(_db, id);
            ReglasDiagnostico.Resolver(clase, ahora, _opciones);

            if (clase.Estado == EstadoClaseDiagnostico.Cancelada)
                throw new BadRequestException("Esta clase ya está cancelada.");
            if (clase.Estado == EstadoClaseDiagnostico.Realizada)
                throw new BadRequestException("Esta clase ya se realizó: no se puede cancelar.");
            if (ReglasDiagnostico.Empezo(clase, ahora))
                throw new BadRequestException("La clase ya empezó: no se puede cancelar.");

            clase.Estado = EstadoClaseDiagnostico.Cancelada;
            foreach (var inscripcion in clase.Inscripciones.Where(i => ReglasDiagnostico.EstaActiva(i.Estado)))
            {
                inscripcion.Estado = EstadoInscripcionDiagnostico.Cancelada;
                inscripcion.MotivoCancelacion = MotivoCancelacionInscripcion.ClaseCancelada;
            }

            await _db.SaveChangesAsync();
        });
    }

    // --- Asistencia ----------------------------------------------------------------------

    // Desde la hora de inicio, sobre inscripciones Confirmada. Se puede volver a llamar para
    // corregir (Asistio <-> Ausente) hasta que se registra el resultado del diagnostico
    // (ODO-03). El bloqueo cuenta las Ausente al momento de anotarse, asi que corregir una
    // ausencia tambien corrige el bloqueo.
    public async Task<AsistenciaDiagnosticoResponse> MarcarAsistenciaAsync(int inscripcionId, MarcarAsistenciaRequest request)
    {
        var claseId = await _db.InscripcionesDiagnostico
            .Where(i => i.Id == inscripcionId)
            .Select(i => (int?)i.ClaseDiagnosticoId)
            .FirstOrDefaultAsync()
            ?? throw new NotFoundException("No existe la inscripción.");
        var nuevo = request.Asistio!.Value ? EstadoInscripcionDiagnostico.Asistio : EstadoInscripcionDiagnostico.Ausente;

        await ResolutorDiagnostico.EnTransaccionConBloqueoAsync(_db, claseId, async () =>
        {
            var ahora = _reloj.AhoraUtc;
            var clase = await ResolutorDiagnostico.CargarConInscripcionesAsync(_db, claseId);
            var cambio = ReglasDiagnostico.Resolver(clase, ahora, _opciones);
            var inscripcion = clase.Inscripciones.Single(i => i.Id == inscripcionId);

            string? error = null;
            if (clase.Estado == EstadoClaseDiagnostico.Cancelada)
                error = "Esta clase fue cancelada.";
            else if (!ReglasDiagnostico.Empezo(clase, ahora))
                error = $"La asistencia se marca desde que empieza la clase, el {FechaHora(clase.FechaHoraInicio)}.";
            else if (inscripcion.Estado is not (EstadoInscripcionDiagnostico.Confirmada
                     or EstadoInscripcionDiagnostico.Asistio or EstadoInscripcionDiagnostico.Ausente))
                error = "Solo se marca la asistencia de inscripciones confirmadas.";
            else if (inscripcion.Resultado is not null && inscripcion.Estado != nuevo)
                error = "Esta inscripción ya tiene el resultado del diagnóstico: la asistencia ya no se puede cambiar.";

            if (error is not null)
                throw new BadRequestException(error);

            if (inscripcion.Estado != nuevo)
            {
                inscripcion.Estado = nuevo;
                cambio = true;
            }
            if (cambio)
                await _db.SaveChangesAsync();
        });

        return new AsistenciaDiagnosticoResponse(inscripcionId, nuevo);
    }

    // --- Internos ----------------------------------------------------------------------

    private static string FechaHora(DateTime utc) =>
        HorarioArgentina.AHoraLocal(utc).ToString("d/M HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    private sealed record DatosClase(
        int CarreraId, string Titulo, DateTime FechaHoraInicio, int DuracionMinutos, string Lugar,
        string? Indicaciones, int Cupo, DateTime InscripcionDesde, DateTime InscripcionHasta);

    // Reglas que cruzan campos (los Required/Range ya los valido MVC). Mismo orden que los
    // CHECK de la base, para que el usuario vea el mensaje y no un 500.
    private async Task<DatosClase> ValidarAsync(GuardarDiagnosticoRequest request, DateTime ahora)
    {
        var inicio = AUtc(request.FechaHoraInicio!.Value);
        var desde = AUtc(request.InscripcionDesde!.Value);
        var hasta = AUtc(request.InscripcionHasta!.Value);

        if (inicio <= ahora)
            throw new BadRequestException("La clase tiene que empezar en el futuro.");
        if (desde >= hasta)
            throw new BadRequestException("La inscripción tiene que abrir antes de cerrar.");
        if (hasta > inicio)
            throw new BadRequestException("La inscripción tiene que cerrar antes de que empiece la clase.");
        if (!await _db.Carreras.AnyAsync(c => c.CarreraId == request.CarreraId))
            throw new BadRequestException("La carrera indicada no existe.");

        var indicaciones = string.IsNullOrWhiteSpace(request.Indicaciones) ? null : request.Indicaciones.Trim();
        return new DatosClase(
            request.CarreraId!.Value, request.Titulo.Trim(), inicio, request.DuracionMinutos!.Value,
            request.Lugar.Trim(), indicaciones, request.Cupo!.Value, desde, hasta);
    }

    private static void Aplicar(ClaseDiagnostico clase, DatosClase datos)
    {
        clase.CarreraId = datos.CarreraId;
        clase.Titulo = datos.Titulo;
        clase.FechaHoraInicio = datos.FechaHoraInicio;
        clase.DuracionMinutos = datos.DuracionMinutos;
        clase.Lugar = datos.Lugar;
        clase.Indicaciones = datos.Indicaciones;
        clase.Cupo = datos.Cupo;
        clase.InscripcionDesde = datos.InscripcionDesde;
        clase.InscripcionHasta = datos.InscripcionHasta;
    }

    // Npgsql exige Kind = Utc. Una fecha con offset llega como Local y se convierte; una sin
    // zona se toma como UTC (el contrato pide ISO 8601 UTC).
    private static DateTime AUtc(DateTime fecha) => fecha.Kind switch
    {
        DateTimeKind.Utc => fecha,
        DateTimeKind.Local => fecha.ToUniversalTime(),
        _ => DateTime.SpecifyKind(fecha, DateTimeKind.Utc)
    };

    private async Task<DiagnosticoResponse> ObtenerSinResolverAsync(int id, DateTime ahora)
    {
        var fila = await Proyectar(_db.ClasesDiagnostico.AsNoTracking().Where(c => c.Id == id)).FirstOrDefaultAsync()
            ?? throw new NotFoundException(ResolutorDiagnostico.NoExisteClase);
        return ARespuesta(fila, ahora);
    }

    private sealed record FilaClase(ClaseDiagnostico Clase, string CarreraNombre, int Ocupados, int EnEspera);

    private static IQueryable<FilaClase> Proyectar(IQueryable<ClaseDiagnostico> query) =>
        query.Select(c => new FilaClase(
            c,
            c.Carrera.Nombre,
            c.Inscripciones.Count(i =>
                i.Estado == EstadoInscripcionDiagnostico.Inscripta
                || i.Estado == EstadoInscripcionDiagnostico.Confirmada
                || i.Estado == EstadoInscripcionDiagnostico.Asistio
                || i.Estado == EstadoInscripcionDiagnostico.Ausente),
            c.Inscripciones.Count(i => i.Estado == EstadoInscripcionDiagnostico.EnEspera)));

    private static DiagnosticoResponse ARespuesta(FilaClase f, DateTime ahora)
    {
        var c = f.Clase;
        return new DiagnosticoResponse(
            c.Id, c.CarreraId, f.CarreraNombre, c.Titulo, c.FechaHoraInicio, c.DuracionMinutos, c.Lugar,
            c.Indicaciones, c.Cupo, Math.Max(0, c.Cupo - f.Ocupados), f.EnEspera,
            c.InscripcionDesde, c.InscripcionHasta, c.Estado, ReglasDiagnostico.InscripcionAbierta(c, ahora));
    }
}
