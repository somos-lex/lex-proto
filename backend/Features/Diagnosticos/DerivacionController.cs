using Lex.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lex.Api.Features.Diagnosticos;

// Resultado del diagnostico y derivacion a un tipo de clase (ODO-03).
[ApiController]
[Route("api")]
public class DerivacionController : ControllerBase
{
    private readonly IDerivacionService _derivaciones;

    public DerivacionController(IDerivacionService derivaciones)
    {
        _derivaciones = derivaciones;
    }

    /// <summary>
    /// Registra (o corrige) el resultado de una inscripcion Asistio. Apto exige canalId y deriva
    /// al paciente a la cola de ese tipo de clase; NoApto no deriva. Solo facultad.
    /// </summary>
    [HttpPost("inscripciones-diagnostico/{id:int}/resultado")]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(ResultadoDiagnosticoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RegistrarResultado(int id, [FromBody] RegistrarResultadoRequest request) =>
        Ok(await _derivaciones.RegistrarResultadoAsync(id, request));

    /// <summary>Derivaciones de los pacientes del cliente, de la mas nueva a la mas vieja.</summary>
    [HttpGet("derivaciones/mias")]
    [Authorize(Roles = "Cliente")]
    [ProducesResponseType(typeof(IEnumerable<DerivacionResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ListarMias() =>
        Ok(await _derivaciones.ListarMiasAsync(User.GetUsuarioId()));

    /// <summary>Cola de un tipo de clase: derivaciones EnCola, de la mas antigua a la mas nueva. Solo facultad.</summary>
    [HttpGet("canales/{id:int}/derivaciones")]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(IEnumerable<DerivadoCanalResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListarDeCanal(int id) =>
        Ok(await _derivaciones.ListarDeCanalAsync(id));
}
