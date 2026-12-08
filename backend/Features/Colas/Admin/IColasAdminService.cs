namespace Lex.Api.Features.Colas.Admin;

public interface IColasAdminService
{
    Task<PlantonesPaginadosResponse> ListarPlantonesAsync(int? canalId, int? usuarioId, int pagina, int tamano);
    Task<SuspensionesPaginadasResponse> ListarSuspensionesAsync(
        int? canalId, int? usuarioId, bool soloVigentes, int pagina, int tamano);
    Task<SuspensionLevantadaResponse> LevantarSuspensionAsync(int adminId, int idSuspension);
    Task<ColasPorAvisarResponse> ListarPorAvisarAsync(int horas);
    Task<ProcesarColasResponse> ProcesarCanalesAsync();
}
