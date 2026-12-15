using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lex.Api.Features.Colas.Canales;

[ApiController]
[Route("api/canales")]
public class CanalController : ControllerBase
{
    private readonly ICanalService _canales;

    private bool PuedeVerInactivos => User.IsInRole("Admin") || User.IsInRole("AdminFacultad");

    public CanalController(ICanalService canales)
    {
        _canales = canales;
    }

    /// <summary>Canales activos, opcionalmente de una carrera. Publico. Admin y AdminFacultad pueden pedir tambien los inactivos.</summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IEnumerable<CanalResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar(
        [FromQuery] int? carreraId,
        [FromQuery] bool incluirInactivos = false) =>
        Ok(await _canales.ListarAsync(carreraId, incluirInactivos && PuedeVerInactivos));

    /// <summary>Detalle del canal. Un canal inactivo da 404 salvo que lo pida un Admin o AdminFacultad con incluirInactivos=true.</summary>
    [HttpGet("{id:int}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(CanalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Obtener(int id, [FromQuery] bool incluirInactivos = false) =>
        Ok(await _canales.ObtenerAsync(id, incluirInactivos && PuedeVerInactivos));

    [HttpPost]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(CanalResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Crear([FromBody] CrearCanalRequest request)
    {
        var canal = await _canales.CrearAsync(request);
        return CreatedAtAction(nameof(Obtener), new { id = canal.Id }, canal);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(CanalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Actualizar(int id, [FromBody] ActualizarCanalRequest request) =>
        Ok(await _canales.ActualizarAsync(id, request));

    /// <summary>Baja logica. Las entradas y emparejamientos ya creados no se tocan; solo impide anotarse de nuevo.</summary>
    [HttpPost("{id:int}/desactivar")]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(CanalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Desactivar(int id) =>
        Ok(await _canales.CambiarActivoAsync(id, activo: false));

    [HttpPost("{id:int}/activar")]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(CanalResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Activar(int id) =>
        Ok(await _canales.CambiarActivoAsync(id, activo: true));
}
