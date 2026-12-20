using Lex.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lex.Api.Features.Diagnosticos;

// El cliente anota a sus pacientes en clases de diagnostico y ve sus inscripciones (ODO-02).
[ApiController]
[Route("api")]
[Authorize(Roles = "Cliente")]
public class InscripcionDiagnosticoController : ControllerBase
{
    private readonly IInscripcionDiagnosticoService _inscripciones;

    public InscripcionDiagnosticoController(IInscripcionDiagnosticoService inscripciones)
    {
        _inscripciones = inscripciones;
    }

    /// <summary>
    /// Anota a un paciente propio. Si hay lugar queda Inscripta (o Confirmada si faltan menos
    /// de 24 horas); si no, EnEspera con su posicion. 201 en los dos casos.
    /// </summary>
    [HttpPost("diagnosticos/{id:int}/inscripciones")]
    [ProducesResponseType(typeof(InscripcionDiagnosticoResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Inscribir(int id, [FromBody] InscribirDiagnosticoRequest request)
    {
        var inscripcion = await _inscripciones.InscribirAsync(User.GetUsuarioId(), id, request);
        return StatusCode(StatusCodes.Status201Created, inscripcion);
    }

    /// <summary>Todas las inscripciones del cliente: proximas primero, despues las pasadas.</summary>
    [HttpGet("inscripciones-diagnostico/mias")]
    [ProducesResponseType(typeof(IEnumerable<InscripcionDiagnosticoResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListarMias() =>
        Ok(await _inscripciones.ListarMiasAsync(User.GetUsuarioId()));
}
