using System.ComponentModel.DataAnnotations;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Features.Diagnosticos;

// Los atributos de validacion van sobre el parametro del constructor: en un record
// posicional MVC rechaza la metadata puesta en la propiedad.

// --- Requests ------------------------------------------------------------------

// POST y PUT /api/diagnosticos (Admin o AdminFacultad). Las fechas llegan en ISO 8601 UTC.
// Los campos obligatorios van nullable + Required para que un body sin el campo falle en vez
// de caer en silencio en 0 o en DateTime.MinValue. Las reglas que cruzan campos (orden de
// las fechas, clase en el futuro, cupo contra ocupados) las valida el service.
public record GuardarDiagnosticoRequest(
    [Required, Range(1, int.MaxValue)] int? CarreraId,
    [Required, MaxLength(200)] string Titulo,
    [Required] DateTime? FechaHoraInicio,
    [Required, Range(15, 480)] int? DuracionMinutos,
    [Required, MaxLength(300)] string Lugar,
    [MaxLength(2000)] string? Indicaciones,
    [Required, Range(1, 1000)] int? Cupo,
    [Required] DateTime? InscripcionDesde,
    [Required] DateTime? InscripcionHasta
);

// --- Responses -----------------------------------------------------------------

// Lo que cualquiera puede ver de una clase: solo cantidades, nunca datos de personas.
// Ocupados = Cupo - CupoLibre; EnEspera = cantidad en lista de espera. InscripcionAbierta
// dice si hoy se puede anotar a alguien (aunque quede en espera).
public record DiagnosticoResponse(
    int Id,
    int CarreraId,
    string CarreraNombre,
    string Titulo,
    DateTime FechaHoraInicio,
    int DuracionMinutos,
    string Lugar,
    string? Indicaciones,
    int Cupo,
    int CupoLibre,
    int EnEspera,
    DateTime InscripcionDesde,
    DateTime InscripcionHasta,
    EstadoClaseDiagnostico Estado,
    bool InscripcionAbierta
);

// GET /api/diagnosticos/{id}/inscripciones (Admin o AdminFacultad). Datos personales: nunca
// salen en respuestas publicas. TelefonoContacto es el telefono de la cuenta del cliente que
// anoto al paciente (el paciente no tiene telefono propio); puede ser null, igual que el DNI.
public record InscriptoClaseResponse(
    int Id,
    EstadoInscripcionDiagnostico Estado,
    string PacienteNombre,
    string? PacienteDni,
    string? TelefonoContacto,
    DateTime FechaInscripcion
);

// POST /api/inscripciones-diagnostico/{id}/asistencia (Admin o AdminFacultad).
public record MarcarAsistenciaRequest(
    [Required] bool? Asistio
);

// Respuesta de marcar asistencia: la inscripcion y su estado nuevo (Asistio o Ausente).
public record AsistenciaDiagnosticoResponse(
    int Id,
    EstadoInscripcionDiagnostico Estado
);

// --- Inscripciones (cliente) ---------------------------------------------------

// POST /api/diagnosticos/{id}/inscripciones (Cliente).
public record InscribirDiagnosticoRequest(
    [Required, Range(1, int.MaxValue)] int? PacienteId
);

// Una inscripcion vista por el cliente que la hizo. PuedeConfirmarDesde y PuedeConfirmarHasta
// salen de la fecha de la clase (72 y 24 horas antes) y vienen siempre; el boton de confirmar
// va solo con Estado = Inscripta y la hora actual entre las dos. PosicionEnEspera tiene valor
// solo en EnEspera (1 = la proxima en subir); MotivoCancelacion, solo en Cancelada.
public record InscripcionDiagnosticoResponse(
    int Id,
    int ClaseId,
    string ClaseTitulo,
    DateTime FechaHoraInicio,
    string Lugar,
    int PacienteId,
    string PacienteNombre,
    EstadoInscripcionDiagnostico Estado,
    DateTime PuedeConfirmarDesde,
    DateTime PuedeConfirmarHasta,
    int? PosicionEnEspera,
    MotivoCancelacionInscripcion? MotivoCancelacion,
    ResultadoDiagnostico? Resultado,
    string? ObservacionPaciente
);

// --- Resultado y derivacion (ODO-03) ------------------------------------------------

// POST /api/inscripciones-diagnostico/{id}/resultado (Admin o AdminFacultad). CanalId va solo
// con Apto: es el tipo de clase al que se deriva al paciente.
public record RegistrarResultadoRequest(
    [Required] ResultadoDiagnostico? Resultado,
    [Range(1, int.MaxValue)] int? CanalId,
    [MaxLength(300)] string? ObservacionPaciente
);

public record DerivacionResumenResponse(
    int Id,
    int CanalId,
    string CanalNombre,
    EstadoDerivacion Estado
);

// Derivacion es null con NoApto.
public record ResultadoDiagnosticoResponse(
    int InscripcionId,
    ResultadoDiagnostico Resultado,
    DerivacionResumenResponse? Derivacion
);

// GET /api/derivaciones/mias (Cliente). VenceEn es informativo en esta etapa.
public record DerivacionResponse(
    int Id,
    int PacienteId,
    string PacienteNombre,
    int CanalId,
    string CanalNombre,
    EstadoDerivacion Estado,
    DateTime FechaDerivacion,
    DateTime VenceEn
);

// GET /api/canales/{id}/derivaciones (Admin o AdminFacultad). Datos personales: nunca salen
// en respuestas publicas. TelefonoContacto es el de la cuenta del cliente responsable.
public record DerivadoCanalResponse(
    int Id,
    string PacienteNombre,
    string? PacienteDni,
    string? TelefonoContacto,
    DateTime FechaDerivacion
);

