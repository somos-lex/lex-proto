using Lex.Api.Domain.Enums;

namespace Lex.Api.Features.Colas.Emparejamientos;

// --- Responses -----------------------------------------------------------------

// Vista de un Emparejamiento para una de sus dos partes (quien lo pide siempre es una de
// las dos: ver IEmparejamientoService). Lado dice cual es el usuario autenticado; Acepte/
// Reconfirme son SIEMPRE "yo", AceptoElOtro/ReconfirmoElOtro son la otra parte, para que el
// front no tenga que saber si "soy estudiante o paciente" para pintar el estado.
public record EmparejamientoResponse(
    int Id,
    int CanalId,
    string CanalNombre,
    LadoEntradaCola Lado,
    EstadoEmparejamiento Estado,
    DateTime FechaHoraPropuesta,
    DateTime VenceAceptacionEn,
    bool Acepte,
    bool AceptoElOtro,
    DateTime? ReconfirmarHasta,
    bool Reconfirme,
    bool ReconfirmoElOtro,
    MotivoCaidaEmparejamiento? MotivoCaida,
    ParteResponsableCaida? ParteResponsable,
    int? PracticaClinicaId,
    string Lugar,
    int EstudianteId,
    string EstudianteNombre,
    string PacienteNombre
);
