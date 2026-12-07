using Lex.Api.Domain.Enums;

namespace Lex.Api.Features.Colas.Admin;

// --- Responses -----------------------------------------------------------------

public record PlantonAdminResponse(
    int Id,
    int UsuarioId,
    string UsuarioNombre,
    string UsuarioEmail,
    int CanalId,
    string CanalNombre,
    MotivoPlanton Motivo,
    int EmparejamientoId,
    DateTime Fecha
);

public record PlantonesPaginadosResponse(
    IReadOnlyList<PlantonAdminResponse> Items,
    int Total,
    int Pagina,
    int Tamano
);

public record SuspensionAdminResponse(
    int Id,
    int UsuarioId,
    string UsuarioNombre,
    string UsuarioEmail,
    int CanalId,
    string CanalNombre,
    DateTime FechaCreacion,
    DateTime Hasta,
    bool Vigente,
    int? LevantadaPorUsuarioId,
    string? LevantadaPorNombre,
    DateTime? LevantadaEn
);

public record SuspensionesPaginadasResponse(
    IReadOnlyList<SuspensionAdminResponse> Items,
    int Total,
    int Pagina,
    int Tamano
);

public record SuspensionLevantadaResponse(
    int Id,
    int UsuarioId,
    string UsuarioNombre,
    int CanalId,
    string CanalNombre,
    DateTime FechaCreacion,
    DateTime Hasta,
    int LevantadaPorUsuarioId,
    string LevantadaPorNombre,
    DateTime LevantadaEn
);

public record PropuestaPorVencerResponse(
    int EmparejamientoId,
    int CanalId,
    string CanalNombre,
    string MateriaNombre,
    DateTime FechaHoraPropuesta,
    DateTime VenceAceptacionEn,
    string Lugar,
    int EstudianteId,
    string EstudianteNombre,
    string EstudianteEmail,
    bool AceptadoEstudiante,
    int ClienteId,
    string ClienteNombre,
    string ClienteEmail,
    string PacienteNombre,
    bool AceptadoPaciente
);

public record ReconfirmacionProximaResponse(
    int EmparejamientoId,
    int PracticaClinicaId,
    int CanalId,
    string CanalNombre,
    string MateriaNombre,
    DateTime FechaHoraPropuesta,
    DateTime ReconfirmarHasta,
    string Lugar,
    int EstudianteId,
    string EstudianteNombre,
    string EstudianteEmail,
    bool ReconfirmadoEstudiante,
    int ClienteId,
    string ClienteNombre,
    string ClienteEmail,
    string PacienteNombre,
    bool ReconfirmadoPaciente
);

// Insumo para un envio externo de avisos: propuestas por vencer y reconfirmaciones proximas.
public record ColasPorAvisarResponse(
    IReadOnlyList<PropuestaPorVencerResponse> PropuestasPorVencer,
    IReadOnlyList<ReconfirmacionProximaResponse> ReconfirmacionesProximas
);

public record ProcesarColasResponse(
    int CanalesProcesados
);
