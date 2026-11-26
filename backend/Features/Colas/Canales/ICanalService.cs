namespace Lex.Api.Features.Colas.Canales;

public interface ICanalService
{
    Task<IReadOnlyList<CanalResponse>> ListarAsync(int? carreraId, bool incluirInactivos);
    Task<CanalResponse> ObtenerAsync(int id, bool incluirInactivos);
    Task<CanalResponse> CrearAsync(CrearCanalRequest request);
    Task<CanalResponse> ActualizarAsync(int id, ActualizarCanalRequest request);
    Task<CanalResponse> CambiarActivoAsync(int id, bool activo);
}
