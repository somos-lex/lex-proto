using System.Linq.Expressions;
using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Features.Diagnosticos;

// Lo que comparten las operaciones sobre clases de diagnostico: la transaccion con el
// bloqueo de la clase y la puesta al dia "sin cron" antes de leer.
public static class ResolutorDiagnostico
{
    public const string NoExisteClase = "No existe la clase de diagnóstico.";

    // Antes de leer, pone al dia las clases que tienen algo vencido: las Publicadas que ya
    // empezaron (pueden haber terminado) y las que ya cerraron la confirmacion con alguien
    // todavia Inscripta. `filtro` acota a las clases que importan para la lectura. Una sola transaccion y un solo SaveChanges; los bloqueos se toman en orden de
    // id para no cruzarse con otra operacion.
    public static async Task ResolverPendientesAsync(
        AppDbContext db, DateTime ahora, DiagnosticoOptions opciones,
        Expression<Func<ClaseDiagnostico, bool>>? filtro = null)
    {
        var cierreConfirmacion = ahora.AddHours(opciones.ConfirmacionHastaHorasAntes);
        var candidatas = db.ClasesDiagnostico
            .Where(c => c.Estado == EstadoClaseDiagnostico.Publicada
                && (c.FechaHoraInicio <= ahora
                    || (c.FechaHoraInicio <= cierreConfirmacion
                        && c.Inscripciones.Any(i => i.Estado == EstadoInscripcionDiagnostico.Inscripta))));
        if (filtro is not null)
            candidatas = candidatas.Where(filtro);

        var ids = await candidatas.OrderBy(c => c.Id).Select(c => c.Id).ToListAsync();
        if (ids.Count == 0)
            return;

        await EnTransaccionAsync(db, ids, async () =>
        {
            var clases = await db.ClasesDiagnostico
                .Include(c => c.Inscripciones)
                .Where(c => ids.Contains(c.Id))
                .ToListAsync();

            var cambio = false;
            foreach (var clase in clases)
                cambio |= ReglasDiagnostico.Resolver(clase, ahora, opciones);

            if (cambio)
                await db.SaveChangesAsync();
        });
    }

    // Corre `operacion` dentro de una transaccion con la clase bloqueada (404 si no existe).
    public static async Task EnTransaccionConBloqueoAsync(AppDbContext db, int claseId, Func<Task> operacion)
    {
        if (!await db.ClasesDiagnostico.AnyAsync(c => c.Id == claseId))
            throw new NotFoundException(NoExisteClase);

        await EnTransaccionAsync(db, new[] { claseId }, operacion);
    }

    public static async Task<ClaseDiagnostico> CargarConInscripcionesAsync(AppDbContext db, int claseId) =>
        await db.ClasesDiagnostico
            .Include(c => c.Carrera)
            .Include(c => c.Inscripciones)
            .FirstOrDefaultAsync(c => c.Id == claseId)
        ?? throw new NotFoundException(NoExisteClase);

    private static async Task EnTransaccionAsync(AppDbContext db, IEnumerable<int> clasesABloquear, Func<Task> operacion)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            foreach (var id in clasesABloquear)
                await BloqueoClaseDiagnostico.TomarAsync(db, id);
            await operacion();
            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
