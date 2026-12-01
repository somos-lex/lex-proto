using System.ComponentModel.DataAnnotations;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Features.Colas.Canales;

// Los atributos de validacion van sobre el parametro del constructor: en un record
// posicional MVC rechaza la metadata puesta en la propiedad.

// --- Requests ------------------------------------------------------------------

// POST /api/canales (Admin). TipoPaciente es nullable + Required para que un body sin el
// campo falle en vez de caer en silencio en el primer valor del enum (igual que
// PublicarPracticaRequest.TipoPacienteRequerido).
public record CrearCanalRequest(
    [Range(1, int.MaxValue)] int MateriaId,
    [Required, MaxLength(200)] string Nombre,
    [Required] TipoPaciente? TipoPaciente,
    [Range(15, 480)] int DuracionMinutos,
    [MaxLength(2000)] string? RequisitosPrevios
);

// PUT /api/canales/{id} (Admin). La materia no se cambia: las entradas ya en cola se
// anotaron contra ella (mismo criterio que ActualizarMateriaRequest con la carrera).
public record ActualizarCanalRequest(
    [Required, MaxLength(200)] string Nombre,
    [Required] TipoPaciente? TipoPaciente,
    [Range(15, 480)] int DuracionMinutos,
    [MaxLength(2000)] string? RequisitosPrevios
);

// --- Responses -----------------------------------------------------------------

// Lo que cualquiera puede ver de un canal: EstudiantesEsperando/PacientesEsperando son solo
// la CANTIDAD de entradas Esperando de cada lado, nunca nombres ni ids de personas.
public record CanalResponse(
    int Id,
    int MateriaId,
    string MateriaNombre,
    int CarreraId,
    string CarreraNombre,
    string Nombre,
    TipoPaciente TipoPaciente,
    int DuracionMinutos,
    string? RequisitosPrevios,
    bool Activo,
    int EstudiantesEsperando,
    int PacientesEsperando
);
