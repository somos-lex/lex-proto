using Lex.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lex.Api.Features.Colas.Admin;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = "Admin,AdminFacultad")]
public class ColasAdminController : ControllerBase
{
    private readonly IColasAdminService _admin;

    public ColasAdminController(IColasAdminService admin)
    {
        _admin = admin;
    }

    /// <summary>Lista paginada de plantones registrados, filtrable por canal y usuario.</summary>
    [HttpGet("colas/plantones")]
    [ProducesResponseType(typeof(PlantonesPaginadosResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ListarPlantones(
        [FromQuery] int? canalId,
        [FromQuery] int? usuarioId,
        [FromQuery] int pagina = 1,
        [FromQuery] int tamano = 20) =>
        Ok(await _admin.ListarPlantonesAsync(canalId, usuarioId, pagina, tamano));

    /// <summary>Lista paginada de suspensiones, filtrable por canal, usuario y vigencia.</summary>
    [HttpGet("colas/suspensiones")]
    [ProducesResponseType(typeof(SuspensionesPaginadasResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ListarSuspensiones(
        [FromQuery] int? canalId,
        [FromQuery] int? usuarioId,
        [FromQuery] bool soloVigentes = true,
        [FromQuery] int pagina = 1,
        [FromQuery] int tamano = 20) =>
        Ok(await _admin.ListarSuspensionesAsync(canalId, usuarioId, soloVigentes, pagina, tamano));

    /// <summary>Levanta anticipadamente una suspension vigente dejando constancia de quien la levanto (Admin o AdminFacultad).</summary>
    [HttpPost("suspensiones/{id:int}/levantar")]
    [ProducesResponseType(typeof(SuspensionLevantadaResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> LevantarSuspension(int id) =>
        Ok(await _admin.LevantarSuspensionAsync(User.GetUsuarioId(), id));

    /// <summary>Propuestas por vencer y reconfirmaciones proximas dentro de las proximas N horas (1..168).</summary>
    [HttpGet("colas/por-avisar")]
    [ProducesResponseType(typeof(ColasPorAvisarResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> PorAvisar([FromQuery] int horas = 24) =>
        Ok(await _admin.ListarPorAvisarAsync(horas));
}
