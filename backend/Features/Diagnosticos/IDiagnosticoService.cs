namespace Lex.Api.Features.Diagnosticos;

public interface IDiagnosticoService
{
    Task<IReadOnlyList<DiagnosticoResponse>> ListarAsync(int? carreraId, bool incluirTodas);
    Task<DiagnosticoResponse> ObtenerAsync(int id);
    Task<DiagnosticoResponse> CrearAsync(int usuarioId, GuardarDiagnosticoRequest request);
    Task<DiagnosticoResponse> ActualizarAsync(int id, GuardarDiagnosticoRequest request);
    Task CancelarAsync(int id);
    Task<IReadOnlyList<InscriptoClaseResponse>> ListarInscriptosAsync(int id);
    Task<AsistenciaDiagnosticoResponse> MarcarAsistenciaAsync(int inscripcionId, MarcarAsistenciaRequest request);
}
