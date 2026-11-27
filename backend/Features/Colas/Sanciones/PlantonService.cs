using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Features.Colas.Sanciones;

public class PlantonService : IPlantonService
{
    private readonly AppDbContext _db;
    private readonly IReloj _reloj;
    private readonly ColasOptions _opciones;

    public PlantonService(AppDbContext db, IReloj reloj, IOptions<ColasOptions> opciones)
    {
        _db = db;
        _reloj = reloj;
        _opciones = opciones.Value;
    }

    public async Task<SuspensionVigente?> RegistrarAsync(
        int usuarioId,
        int canalId,
        MotivoPlanton motivo,
        int emparejamientoId)
    {
        var nuevaSuspension = await RegistrarSinGuardarAsync(usuarioId, canalId, motivo, emparejamientoId);
        await _db.SaveChangesAsync();

        if (nuevaSuspension is null)
            return null;

        var canalNombre = await _db.CanalesPractica.AsNoTracking()
            .Where(c => c.Id == canalId)
            .Select(c => c.Nombre)
            .FirstAsync();

        return ToSuspensionVigente(
            nuevaSuspension.Id,
            canalId,
            canalNombre,
            nuevaSuspension.FechaCreacion,
            nuevaSuspension.Hasta);
    }

    public async Task<SuspensionCanal?> RegistrarSinGuardarAsync(
        int usuarioId,
        int canalId,
        MotivoPlanton motivo,
        int emparejamientoId)
    {
        var ahora = DateTime.SpecifyKind(_reloj.AhoraUtc, DateTimeKind.Utc);

        var planton = new Planton
        {
            UsuarioId = usuarioId,
            CanalId = canalId,
            Motivo = motivo,
            EmparejamientoId = emparejamientoId,
            Fecha = ahora
        };
        _db.Plantones.Add(planton);

        if (!_opciones.SancionesActivas)
            return null;

        var desde = ahora.AddDays(-_opciones.VentanaPlantonesDias);

        var ultimaSuspensionFecha = await _db.SuspensionesCanal.AsNoTracking()
            .Where(s => s.UsuarioId == usuarioId && s.CanalId == canalId)
            .OrderByDescending(s => s.FechaCreacion)
            .ThenByDescending(s => s.Id)
            .Select(s => (DateTime?)s.FechaCreacion)
            .FirstOrDefaultAsync();

        var query = _db.Plantones.AsNoTracking()
            .Where(p => p.UsuarioId == usuarioId
                     && p.CanalId == canalId
                     && p.Fecha >= desde);

        if (ultimaSuspensionFecha is DateTime fechaSuspension)
            query = query.Where(p => p.Fecha > fechaSuspension);

        var previosEnVentana = await query.CountAsync();

        if (previosEnVentana + 1 < _opciones.PlantonesParaSuspender)
            return null;

        var nuevaSuspension = new SuspensionCanal
        {
            UsuarioId = usuarioId,
            CanalId = canalId,
            FechaCreacion = ahora,
            Hasta = ahora.AddDays(_opciones.DuracionSuspensionDias)
        };
        _db.SuspensionesCanal.Add(nuevaSuspension);
        return nuevaSuspension;
    }

    public async Task<SuspensionVigente?> EstaSuspendidoAsync(int usuarioId, int canalId)
    {
        var ahora = DateTime.SpecifyKind(_reloj.AhoraUtc, DateTimeKind.Utc);

        var suspension = await _db.SuspensionesCanal.AsNoTracking()
            .Where(s => s.UsuarioId == usuarioId
                     && s.CanalId == canalId
                     && s.Hasta > ahora)
            .OrderByDescending(s => s.Hasta)
            .ThenByDescending(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.CanalId,
                CanalNombre = s.Canal.Nombre,
                s.FechaCreacion,
                s.Hasta
            })
            .FirstOrDefaultAsync();

        return suspension is null
            ? null
            : ToSuspensionVigente(
                suspension.Id,
                suspension.CanalId,
                suspension.CanalNombre,
                suspension.FechaCreacion,
                suspension.Hasta);
    }

    public static string FormatearMensajeSuspension(string canalNombre, DateTime hastaUtc) =>
        $"Tenés una suspensión vigente en el canal '{canalNombre}' hasta el {HorarioArgentina.Describir(hastaUtc)} " +
        "por acumulación de plantones; vas a poder volver a anotarte después de esa fecha.";

    private static SuspensionVigente ToSuspensionVigente(
        int id,
        int canalId,
        string canalNombre,
        DateTime fechaCreacion,
        DateTime hasta) => new(
            id,
            canalId,
            canalNombre,
            fechaCreacion,
            hasta,
            FormatearMensajeSuspension(canalNombre, hasta));
}
