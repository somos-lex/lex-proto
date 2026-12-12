using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lex.Api.Features.Facultad;

// Cuentas de facultad (ODO-01). Solo Admin de LEX: un AdminFacultad no puede crear otras
// cuentas de facultad. Detras del interruptor Facultad:Habilitado (apagado = 404).
[ApiController]
[Route("api/admin/facultad/usuarios")]
[Authorize(Roles = "Admin")]
public class UsuarioFacultadController : ControllerBase
{
    private readonly IUsuarioFacultadService _usuarios;

    public UsuarioFacultadController(IUsuarioFacultadService usuarios)
    {
        _usuarios = usuarios;
    }

    /// <summary>Crea una cuenta activa con rol AdminFacultad, sin perfil de cliente ni de estudiante. 400 si el email ya existe.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(UsuarioFacultadCreadoResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Crear([FromBody] CrearUsuarioFacultadRequest request) =>
        StatusCode(StatusCodes.Status201Created, await _usuarios.CrearAsync(request));

    /// <summary>Cuentas de facultad, activas e inactivas, ordenadas por nombre.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<UsuarioFacultadResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Listar() =>
        Ok(await _usuarios.ListarAsync());

    /// <summary>Da de baja (activo: false) o reactiva (activo: true) una cuenta de facultad, sin borrarla. 404 si el id no es una cuenta de facultad.</summary>
    [HttpPut("{id:int}/activo")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CambiarActivo(int id, [FromBody] CambiarActivoUsuarioFacultadRequest request)
    {
        await _usuarios.CambiarActivoAsync(id, request.Activo!.Value);
        return NoContent();
    }
}
