using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Features.Colas.Admin;

// Operaciones de administracion y gancho de procesamiento para las colas del Banco de
// Turnos: consulta de plantones, levantamiento de suspensiones, listado de avisos
// pendientes y procesamiento por canal. Sin dinero ni envio real de notificaciones.
public class ColasAdminService : IColasAdminService
{
    private const int MaxHorasAviso = 168;
    private const int MaxTamanoPagina = 100;

    private const string IndiceEmparejamientoEntradaEstudiante = "ux_emparejamiento_entrada_estudiante_vivo";
    private const string IndiceEmparejamientoEntradaPaciente = "ux_emparejamiento_entrada_paciente_vivo";

    private readonly AppDbContext _db;
    private readonly IReloj _reloj;
    private readonly IProcesadorCanal _procesador;

    public ColasAdminService(AppDbContext db, IReloj reloj, IProcesadorCanal procesador)
    {
        _db = db;
        _reloj = reloj;
        _procesador = procesador;
    }

    // --- Plantones -----------------------------------------------------------------

    public async Task<PlantonesPaginadosResponse> ListarPlantonesAsync(
        int? canalId, int? usuarioId, int pagina, int tamano)
    {
        if (pagina < 1)
            throw new BadRequestException("El número de página tiene que ser mayor o igual a 1.");
        if (tamano is < 1 or > MaxTamanoPagina)
            throw new BadRequestException($"El tamaño de página tiene que estar entre 1 y {MaxTamanoPagina}.");

        var query = _db.Plantones.AsNoTracking();

        if (canalId is int canal)
            query = query.Where(p => p.CanalId == canal);
        if (usuarioId is int usuario)
            query = query.Where(p => p.UsuarioId == usuario);

        var total = await query.CountAsync();

        var items = await query
            .OrderByDescending(p => p.Fecha)
            .ThenByDescending(p => p.Id)
            .Skip((pagina - 1) * tamano)
            .Take(tamano)
            .Select(p => new PlantonAdminResponse(
                p.Id,
                p.UsuarioId,
                p.Usuario.NombreCompleto,
                p.Usuario.Email,
                p.CanalId,
                p.Canal.Nombre,
                p.Motivo,
                p.EmparejamientoId,
                p.Fecha))
            .ToListAsync();

        return new PlantonesPaginadosResponse(items, total, pagina, tamano);
    }

    // --- Suspensiones --------------------------------------------------------------

    public async Task<SuspensionesPaginadasResponse> ListarSuspensionesAsync(
        int? canalId, int? usuarioId, bool soloVigentes, int pagina, int tamano)
    {
        if (pagina < 1)
            throw new BadRequestException("El número de página tiene que ser mayor o igual a 1.");
        if (tamano is < 1 or > MaxTamanoPagina)
            throw new BadRequestException($"El tamaño de página tiene que estar entre 1 y {MaxTamanoPagina}.");

        var ahora = Ahora();

        var query = _db.SuspensionesCanal.AsNoTracking();

        if (canalId is int canal)
            query = query.Where(s => s.CanalId == canal);
        if (usuarioId is int usuario)
            query = query.Where(s => s.UsuarioId == usuario);
        if (soloVigentes)
            query = query.Where(s => s.Hasta > ahora);

        var total = await query.CountAsync();

        var items = await query
            .OrderByDescending(s => s.FechaCreacion)
            .ThenByDescending(s => s.Id)
            .Skip((pagina - 1) * tamano)
            .Take(tamano)
            .Select(s => new SuspensionAdminResponse(
                s.Id,
                s.UsuarioId,
                s.Usuario.NombreCompleto,
                s.Usuario.Email,
                s.CanalId,
                s.Canal.Nombre,
                s.FechaCreacion,
                s.Hasta,
                s.Hasta > ahora,
                s.LevantadaPorUsuarioId,
                s.LevantadaPor != null ? s.LevantadaPor.NombreCompleto : null,
                s.LevantadaEn))
            .ToListAsync();

        return new SuspensionesPaginadasResponse(items, total, pagina, tamano);
    }

    // Termina la suspension anticipadamente fijando Hasta = ahora (asi EstaSuspendidoAsync
    // deja de considerarla vigente sin tocar su logica) y deja constancia del admin y la
    // fecha. FechaCreacion queda intacta: PlantonService sigue contando desde ahi, asi que
    // los plantones previos no vuelven a suspender al usuario.
    public async Task<SuspensionLevantadaResponse> LevantarSuspensionAsync(int adminId, int idSuspension)
    {
        var ahora = Ahora();

        var suspension = await _db.SuspensionesCanal
            .Include(s => s.Usuario)
            .Include(s => s.Canal)
            .FirstOrDefaultAsync(s => s.Id == idSuspension)
            ?? throw new NotFoundException($"No existe la suspensión {idSuspension}.");

        if (suspension.LevantadaEn is not null)
            throw new BadRequestException("Esta suspensión ya fue levantada.");

        if (suspension.Hasta <= ahora)
            throw new BadRequestException("Esta suspensión ya venció: no hace falta levantarla.");

        suspension.Hasta = ahora;
        suspension.LevantadaPorUsuarioId = adminId;
        suspension.LevantadaEn = ahora;

        await _db.SaveChangesAsync();

        var adminNombre = await _db.Usuarios.AsNoTracking()
            .Where(u => u.UsuarioId == adminId)
            .Select(u => u.NombreCompleto)
            .FirstAsync();

        return new SuspensionLevantadaResponse(
            suspension.Id,
            suspension.UsuarioId,
            suspension.Usuario.NombreCompleto,
            suspension.CanalId,
            suspension.Canal.Nombre,
            suspension.FechaCreacion,
            suspension.Hasta,
            adminId,
            adminNombre,
            ahora);
    }

    // --- Por avisar ----------------------------------------------------------------

    // Modelo equivalente a PracticaService.ListarPorRecordarAsync: devuelve lo que vence
    // dentro de las proximas N horas (1..168) para que un envio externo lo consuma.
    public async Task<ColasPorAvisarResponse> ListarPorAvisarAsync(int horas)
    {
        if (horas is < 1 or > MaxHorasAviso)
            throw new BadRequestException($"La ventana tiene que estar entre 1 y {MaxHorasAviso} horas.");

        var ahora = Ahora();
        var hasta = ahora.AddHours(horas);

        var propuestas = await _db.Emparejamientos.AsNoTracking()
            .Where(e => e.Estado == EstadoEmparejamiento.PendienteAceptacion
                     && e.VenceAceptacionEn > ahora
                     && e.VenceAceptacionEn <= hasta)
            .OrderBy(e => e.VenceAceptacionEn)
            .ThenBy(e => e.Id)
            .Select(e => new PropuestaPorVencerResponse(
                e.Id,
                e.EntradaEstudiante.CanalId,
                e.EntradaEstudiante.Canal.Nombre,
                e.EntradaEstudiante.Canal.Materia.Nombre,
                e.FechaHoraPropuesta,
                e.VenceAceptacionEn,
                e.EntradaEstudiante.Lugar!,
                e.EntradaEstudiante.EstudianteId!.Value,
                e.EntradaEstudiante.Estudiante!.Usuario.NombreCompleto,
                e.EntradaEstudiante.Estudiante.Usuario.Email,
                e.AceptadoEstudianteEn != null,
                e.EntradaPaciente.ClienteId!.Value,
                e.EntradaPaciente.Cliente!.Usuario.NombreCompleto,
                e.EntradaPaciente.Cliente.Usuario.Email,
                e.EntradaPaciente.Paciente!.NombreCompleto,
                e.AceptadoPacienteEn != null))
            .ToListAsync();

        var reconfirmaciones = await _db.Emparejamientos.AsNoTracking()
            .Where(e => e.Estado == EstadoEmparejamiento.Confirmado
                     && e.PracticaClinicaId != null
                     && e.ReconfirmarHasta != null
                     && e.ReconfirmarHasta > ahora
                     && e.ReconfirmarHasta <= hasta
                     && (e.ReconfirmadoEstudianteEn == null || e.ReconfirmadoPacienteEn == null))
            .OrderBy(e => e.ReconfirmarHasta)
            .ThenBy(e => e.Id)
            .Select(e => new ReconfirmacionProximaResponse(
                e.Id,
                e.PracticaClinicaId!.Value,
                e.EntradaEstudiante.CanalId,
                e.EntradaEstudiante.Canal.Nombre,
                e.EntradaEstudiante.Canal.Materia.Nombre,
                e.FechaHoraPropuesta,
                e.ReconfirmarHasta!.Value,
                e.EntradaEstudiante.Lugar!,
                e.EntradaEstudiante.EstudianteId!.Value,
                e.EntradaEstudiante.Estudiante!.Usuario.NombreCompleto,
                e.EntradaEstudiante.Estudiante.Usuario.Email,
                e.ReconfirmadoEstudianteEn != null,
                e.EntradaPaciente.ClienteId!.Value,
                e.EntradaPaciente.Cliente!.Usuario.NombreCompleto,
                e.EntradaPaciente.Cliente.Usuario.Email,
                e.EntradaPaciente.Paciente!.NombreCompleto,
                e.ReconfirmadoPacienteEn != null))
            .ToListAsync();

        return new ColasPorAvisarResponse(propuestas, reconfirmaciones);
    }

    // --- Procesamiento interno -----------------------------------------------------

    // Recorre todos los canales con actividad pendiente: entradas Esperando/EnPropuesta o
    // emparejamientos vivos (PendienteAceptacion/Confirmado, cuyas entradas Confirmado
    // ya estan en Emparejada). Cada canal corre en su propia transaccion con su bloqueo
    // cooperativo y su propio SaveChanges (ProcesadorCanal nunca guarda por su cuenta).
    public async Task<ProcesarColasResponse> ProcesarCanalesAsync()
    {
        var canalesConEntradas = await _db.EntradasCola.AsNoTracking()
            .Where(e => e.Estado == EstadoEntradaCola.Esperando || e.Estado == EstadoEntradaCola.EnPropuesta)
            .Select(e => e.CanalId)
            .Distinct()
            .ToListAsync();

        var canalesConEmparejamientos = await _db.Emparejamientos.AsNoTracking()
            .Where(e => e.Estado == EstadoEmparejamiento.PendienteAceptacion || e.Estado == EstadoEmparejamiento.Confirmado)
            .Select(e => e.EntradaEstudiante.CanalId)
            .Distinct()
            .ToListAsync();

        var canales = canalesConEntradas
            .Union(canalesConEmparejamientos)
            .OrderBy(id => id)
            .ToList();

        foreach (var canalId in canales)
        {
            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                await BloqueoCanal.TomarAsync(_db, canalId);
                await _procesador.ProcesarAsync(_db, canalId);
                await GuardarCambiosMotorAsync();
                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }

            _db.ChangeTracker.Clear();
        }

        return new ProcesarColasResponse(canales.Count);
    }

    private DateTime Ahora() => DateTime.SpecifyKind(_reloj.AhoraUtc, DateTimeKind.Utc);

    private async Task GuardarCambiosMotorAsync()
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
