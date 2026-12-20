using Lex.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lex.Api.Features.Diagnosticos;

// Clases de diagnostico (ODO-02). Leer es publico y solo muestra cantidades; publicar,
// editar, cancelar y ver inscriptos es de la facultad (Admin o AdminFacultad).
[ApiController]
[Route("api/diagnosticos")]
public class DiagnosticoController : ControllerBase
{
    private readonly IDiagnosticoService _diagnosticos;

    private bool EsFacultad => User.IsInRole("Admin") || User.IsInRole("AdminFacultad");

    public DiagnosticoController(IDiagnosticoService diagnosticos)
    {
        _diagnosticos = diagnosticos;
    }

    /// <summary>
    /// Clases Publicadas y futuras, por fecha, opcionalmente de una carrera. Publico.
    /// Admin y AdminFacultad pueden pedir todas (pasadas, Realizadas y Canceladas) con
    /// incluirTodas=true; a cualquier otro el parametro se le ignora.
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IEnumerable<DiagnosticoResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar([FromQuery] int? carreraId, [FromQuery] bool incluirTodas = false) =>
        Ok(await _diagnosticos.ListarAsync(carreraId, incluirTodas && EsFacultad));

    /// <summary>Detalle de una clase en cualquier estado. Publico.</summary>
    [HttpGet("{id:int}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(DiagnosticoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Obtener(int id) =>
        Ok(await _diagnosticos.ObtenerAsync(id));

    [HttpPost]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(DiagnosticoResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Crear([FromBody] GuardarDiagnosticoRequest request)
    {
        var clase = await _diagnosticos.CrearAsync(User.GetUsuarioId(), request);
        return CreatedAtAction(nameof(Obtener), new { id = clase.Id }, clase);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(DiagnosticoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Actualizar(int id, [FromBody] GuardarDiagnosticoRequest request) =>
        Ok(await _diagnosticos.ActualizarAsync(id, request));

    /// <summary>Cancela la clase antes de que empiece. Sus inscripciones activas pasan a Cancelada, sin sancion.</summary>
    [HttpPost("{id:int}/cancelar")]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Cancelar(int id)
    {
        await _diagnosticos.CancelarAsync(id);
        return NoContent();
    }

    /// <summary>Inscripciones de la clase en todos los estados, con DNI y telefono de contacto. Solo facultad.</summary>
    [HttpGet("{id:int}/inscripciones")]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(IEnumerable<InscriptoClaseResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListarInscriptos(int id) =>
        Ok(await _diagnosticos.ListarInscriptosAsync(id));

    /// <summary>
    /// Marca si el paciente vino (asistio = true) o falto (false). Desde la hora de inicio y
    /// sobre inscripciones confirmadas; se puede volver a llamar para corregir. Solo facultad.
    /// </summary>
    [HttpPost("~/api/inscripciones-diagnostico/{id:int}/asistencia")]
    [Authorize(Roles = "Admin,AdminFacultad")]
    [ProducesResponseType(typeof(AsistenciaDiagnosticoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarcarAsistencia(int id, [FromBody] MarcarAsistenciaRequest request) =>
        Ok(await _diagnosticos.MarcarAsistenciaAsync(id, request));
}
