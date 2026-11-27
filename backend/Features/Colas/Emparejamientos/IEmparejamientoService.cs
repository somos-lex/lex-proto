using Lex.Api.Domain.Enums;

namespace Lex.Api.Features.Colas.Emparejamientos;

// Ciclo de vida de un Emparejamiento ya creado por el motor (ticket 05): aceptar,
// rechazar, reconfirmar y la caida (vencimientos, rechazo, y en el futuro cancelacion del
// ticket 07). Sin dinero: no inyecta PagoService, TrabajoService, TurnoService ni
// SesionService. Un emparejamiento ajeno responde 404, igual que el resto del repo.
public interface IEmparejamientoService
{
    /// <summary>
    /// Los emparejamientos del usuario autenticado (como estudiante o como cliente
    /// responsable del paciente), en cualquier canal. Resuelve antes los vencimientos de
    /// cada canal involucrado, para que nunca se muestre como vivo algo ya caído.
    /// </summary>
    Task<IReadOnlyList<EmparejamientoResponse>> ListarMiasAsync(int usuarioId);

    /// <summary>
    /// Registra la aceptación de quien llama. Cuando ya aceptaron las dos partes, confirma:
    /// crea la PracticaClinica (Cubierta) y la InscripcionPractica (Inscripta), pasa las dos
    /// entradas a Emparejada y fija ReconfirmarHasta. Idempotente si quien llama ya había
    /// aceptado.
    /// </summary>
    Task<EmparejamientoResponse> AceptarAsync(int usuarioId, int idEmparejamiento);

    /// <summary>Rechaza la propuesta (solo antes de confirmarse). Sin plantón: ver CaerAsync.</summary>
    Task<EmparejamientoResponse> RechazarAsync(int usuarioId, int idEmparejamiento);

    /// <summary>
    /// Registra la reconfirmación de quien llama (solo en Confirmado y antes de
    /// ReconfirmarHasta). Idempotente si quien llama ya había reconfirmado.
    /// </summary>
    Task<EmparejamientoResponse> ReconfirmarAsync(int usuarioId, int idEmparejamiento);

    /// <summary>
    /// Hace caer un emparejamiento vivo (PendienteAceptacion o Confirmado) por el motivo y la
    /// parte responsable dados, con el plantón que corresponda y la práctica/inscripción
    /// canceladas si ya existían, y vuelve a correr el emparejamiento del canal en la misma
    /// transacción. Pensado para que lo reutilice quien cancele un turno ya confirmado
    /// (ticket 07): no hace el chequeo de "es mío" porque ese es responsabilidad del llamador.
    /// Devuelve null si el emparejamiento ya no estaba vivo (nada que hacer: idempotente).
    /// </summary>
    Task<EmparejamientoResponse?> CaerAsync(int idEmparejamiento, MotivoCaidaEmparejamiento motivo, ParteResponsableCaida parteResponsable);
}
