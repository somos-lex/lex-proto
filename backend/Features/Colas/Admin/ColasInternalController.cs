using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Lex.Api.Features.Colas.Admin;

// Gancho interno para un cron externo (sin cablear). Protegido por un secreto en el
// header X-Colas-Secreto (Colas:SecretoProcesamiento). Si el secreto no esta configurado,
// responde 404 para que no quede expuesto por accidente.
[ApiController]
[Route("api/internal/colas")]
[AllowAnonymous]
public class ColasInternalController : ControllerBase
{
    public const string HeaderSecreto = "X-Colas-Secreto";

    private readonly IColasAdminService _admin;
    private readonly ColasOptions _opciones;

    public ColasInternalController(IColasAdminService admin, IOptions<ColasOptions> opciones)
    {
        _admin = admin;
        _opciones = opciones.Value;
    }

    /// <summary>Resuelve vencimientos y re-empareja los canales con actividad pendiente.</summary>
    [HttpPost("procesar")]
    [ProducesResponseType(typeof(ProcesarColasResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Procesar()
    {
        if (string.IsNullOrWhiteSpace(_opciones.SecretoProcesamiento))
            return NotFound();

        if (!Request.Headers.TryGetValue(HeaderSecreto, out var valores))
            return NotFound();

        var recibido = valores.FirstOrDefault();
        if (string.IsNullOrEmpty(recibido))
            return NotFound();

        var esperadoBytes = Encoding.UTF8.GetBytes(_opciones.SecretoProcesamiento);
        var recibidoBytes = Encoding.UTF8.GetBytes(recibido);
        if (!CryptographicOperations.FixedTimeEquals(esperadoBytes, recibidoBytes))
            return NotFound();

        return Ok(await _admin.ProcesarCanalesAsync());
    }
}
