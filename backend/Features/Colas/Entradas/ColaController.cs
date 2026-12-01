using Lex.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lex.Api.Features.Colas.Entradas;

// Las entradas ya creadas, vistas y operadas por su dueño (estudiante o cliente), sin
// colgar de un canal concreto: una persona puede tener entradas activas en varios canales a
// la vez. El alta (POST .../cola/estudiante|paciente) vive en EntradaController.
[ApiController]
[Route("api/cola")]
[Authorize]
public class ColaController : ControllerBase
{
    private readonly IEntradaService _entradas;

    public ColaController(IEntradaService entradas)
    {
        _entradas = entradas;
    }

    /// <summary>Entradas del usuario autenticado, como estudiante y/o como cliente, en cualquier canal.</summary>
    [HttpGet("mias")]
    [ProducesResponseType(typeof(IEnumerable<EntradaResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Mias() =>
        Ok(await _entradas.ListarMiasAsync(User.GetUsuarioId()));

    /// <summary>Reemplaza las franjas de una entrada propia. Solo mientras está Esperando.</summary>
    [HttpPut("{id:int}/franjas")]
    [ProducesResponseType(typeof(EntradaResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ActualizarFranjas(int id, [FromBody] ActualizarFranjasRequest request) =>
        Ok(await _entradas.ActualizarFranjasAsync(User.GetUsuarioId(), id, request));

    /// <summary>Extiende la vigencia de una entrada propia, sin cambiar la fecha de ingreso.</summary>
    [HttpPost("{id:int}/renovar")]
    [ProducesResponseType(typeof(EntradaResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Renovar(int id) =>
        Ok(await _entradas.RenovarAsync(User.GetUsuarioId(), id));

    /// <summary>Cancela una entrada propia en Esperando.</summary>
    [HttpPost("{id:int}/cancelar")]
    [ProducesResponseType(typeof(EntradaResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Cancelar(int id) =>
        Ok(await _entradas.CancelarAsync(User.GetUsuarioId(), id));
}
