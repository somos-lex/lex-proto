using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Features.Colas.Sanciones;

// Suspensión vigente de un usuario en un canal concreto. Se resuelve al leer (Hasta > ahora).
// El ticket 04 usa Mensaje al responder 400 cuando alguien suspendido intenta anotarse.
public record SuspensionVigente(
    int Id,
    int CanalId,
    string CanalNombre,
    DateTime FechaCreacion,
    DateTime Hasta,
    string Mensaje);

// Servicio interno de plantones y suspensiones por canal. Sin endpoints propios: lo usan
// entradas, emparejamientos, prácticas y admin. No toca dinero ni servicios del escrow.
public interface IPlantonService
{
    /// <summary>
    /// Guarda el plantón siempre, con Colas:SancionesActivas prendido o apagado. Si el
    /// interruptor está en true y el usuario alcanzó el umbral de plantones en ese canal
    /// dentro de la ventana y posteriores a su última suspensión, crea la suspensión y la
    /// devuelve; en caso contrario devuelve null.
    /// </summary>
    Task<SuspensionVigente?> RegistrarAsync(
        int usuarioId,
        int canalId,
        MotivoPlanton motivo,
        int emparejamientoId);

    /// <summary>
    /// Misma lógica que <see cref="RegistrarAsync"/> (planton + suspensión si corresponde),
    /// pero sin llamar SaveChanges: deja todo pendiente en el ChangeTracker para que lo
    /// persista el único SaveChanges de quien la invoca. La usa el ticket 06 (caída de un
    /// Emparejamiento) porque una de sus dos llamadas puede originarse dentro de
    /// ProcesadorCanal, que por contrato nunca guarda por su cuenta (ver Motor/ProcesadorCanal.cs).
    /// Devuelve la SuspensionCanal recién creada (su Id todavía no existe hasta ese SaveChanges), o null.
    /// </summary>
    Task<SuspensionCanal?> RegistrarSinGuardarAsync(
        int usuarioId,
        int canalId,
        MotivoPlanton motivo,
        int emparejamientoId);

    /// <summary>
    /// Devuelve la suspensión vigente del usuario en ese canal (Hasta > ahora), o null si
    /// no está suspendido.
    /// </summary>
    Task<SuspensionVigente?> EstaSuspendidoAsync(int usuarioId, int canalId);
}
