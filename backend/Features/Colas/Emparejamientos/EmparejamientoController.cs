using Lex.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lex.Api.Features.Colas.Emparejamientos;

// Ciclo de aceptacion/rechazo/reconfirmacion de un Emparejamiento ya propuesto por el motor
// (ticket 05). Sin Roles especifico: tanto un estudiante como un cliente pueden ser cualquiera
// de las dos partes de un emparejamiento propio.
[ApiController]
[Route("api/emparejamientos")]
[Authorize]
public class EmparejamientoController : ControllerBase
{
    private readonly IEmparejamientoService _emparejamientos;

    public EmparejamientoController(IEmparejamientoService emparejamientos)
    {
        _emparejamientos = emparejamientos;
    }

    /// <summary>Los emparejamientos del usuario autenticado, en cualquier canal.</summary>
    [HttpGet("mios")]
    [ProducesResponseType(typeof(IEnumerable<EmparejamientoResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Mios() =>
        Ok(await _emparejamientos.ListarMiasAsync(User.GetUsuarioId()));

    /// <summary>Acepta la propuesta. Confirma cuando también aceptó la otra parte.</summary>
    [HttpPost("{id:int}/aceptar")]
    [ProducesResponseType(typeof(EmparejamientoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Aceptar(int id) =>
        Ok(await _emparejamientos.AceptarAsync(User.GetUsuarioId(), id));

    /// <summary>Rechaza la propuesta (solo antes de confirmarse). Sin plantón.</summary>
    [HttpPost("{id:int}/rechazar")]
    [ProducesResponseType(typeof(EmparejamientoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Rechazar(int id) =>
        Ok(await _emparejamientos.RechazarAsync(User.GetUsuarioId(), id));

    /// <summary>Reconfirma un emparejamiento Confirmado, antes de la ventana límite.</summary>
    [HttpPost("{id:int}/reconfirmar")]
    [ProducesResponseType(typeof(EmparejamientoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reconfirmar(int id) =>
        Ok(await _emparejamientos.ReconfirmarAsync(User.GetUsuarioId(), id));
}
