using Lex.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lex.Api.Features.Colas.Entradas;

// Alta en la cola de un canal, de cualquiera de los dos lados. El resto de las operaciones
// sobre una entrada ya creada (listar, editar franjas, renovar, cancelar) vive en
// ColaController bajo api/cola: una entrada se opera por su propio id, sin colgar del canal.
[ApiController]
[Route("api/canales/{idCanal:int}/cola")]
public class EntradaController : ControllerBase
{
    private readonly IEntradaService _entradas;

    public EntradaController(IEntradaService entradas)
    {
        _entradas = entradas;
    }

    /// <summary>Anota al estudiante autenticado en la cola del canal, con su lugar y sus franjas.</summary>
    [HttpPost("estudiante")]
    [Authorize(Roles = "Estudiante")]
    [ProducesResponseType(typeof(EntradaResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AnotarseEstudiante(int idCanal, [FromBody] AnotarseEstudianteRequest request)
    {
        var entrada = await _entradas.AnotarseEstudianteAsync(User.GetUsuarioId(), idCanal, request);
        return StatusCode(StatusCodes.Status201Created, entrada);
    }

    /// <summary>Anota a un paciente propio en la cola del canal, aceptando los requisitos previos.</summary>
    [HttpPost("paciente")]
    [Authorize(Roles = "Cliente")]
    [ProducesResponseType(typeof(EntradaResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AnotarsePaciente(int idCanal, [FromBody] AnotarsePacienteRequest request)
    {
        var entrada = await _entradas.AnotarsePacienteAsync(User.GetUsuarioId(), idCanal, request);
        return StatusCode(StatusCodes.Status201Created, entrada);
    }
}
