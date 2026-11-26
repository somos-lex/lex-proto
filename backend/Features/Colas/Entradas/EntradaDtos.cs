using System.ComponentModel.DataAnnotations;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Features.Colas.Entradas;

// Los atributos de validacion van sobre el parametro del constructor: en un record
// posicional MVC rechaza la metadata puesta en la propiedad.

// --- Requests ------------------------------------------------------------------

// Mismo formato que CrearBloqueDisponibilidadRequest (dia + horas locales de Argentina),
// pero no es la misma tabla: ver el modelo de Colas sobre por que las franjas son propias de
// cada entrada.
public record FranjaRequest(DiaSemana DiaSemana, TimeOnly HoraInicio, TimeOnly HoraFin);

// POST /api/canales/{id}/cola/estudiante.
public record AnotarseEstudianteRequest(
    [Required, MaxLength(200)] string Lugar,
    [Required, MinLength(1), MaxLength(14)] List<FranjaRequest> Franjas
);

// POST /api/canales/{id}/cola/paciente. RequisitosAceptados tiene que venir en true: no hay
// forma de anotarse sin aceptarlos (mismo criterio que InscribirPracticaRequest).
public record AnotarsePacienteRequest(
    [Range(1, int.MaxValue)] int PacienteId,
    bool RequisitosAceptados,
    [Required, MinLength(1), MaxLength(14)] List<FranjaRequest> Franjas
);

// PUT /api/cola/{id}/franjas.
public record ActualizarFranjasRequest(
    [Required, MinLength(1), MaxLength(14)] List<FranjaRequest> Franjas
);

// --- Responses -----------------------------------------------------------------

public record FranjaResponse(int Id, DiaSemana DiaSemana, TimeOnly HoraInicio, TimeOnly HoraFin);

// Vista de una entrada para su dueño (estudiante o cliente). Lugar y Paciente* son nulos
// segun el lado (ver EntradaCola).
public record EntradaResponse(
    int Id,
    int CanalId,
    string CanalNombre,
    LadoEntradaCola Lado,
    EstadoEntradaCola Estado,
    DateTime FechaIngreso,
    DateTime VenceEn,
    string? Lugar,
    int? PacienteId,
    string? PacienteNombre,
    bool? RequisitosAceptados,
    DateTime? FechaAceptacionRequisitos,
    IReadOnlyList<FranjaResponse> Franjas
);
