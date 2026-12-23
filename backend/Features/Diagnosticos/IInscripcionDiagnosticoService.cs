namespace Lex.Api.Features.Diagnosticos;

public interface IInscripcionDiagnosticoService
{
    Task<InscripcionDiagnosticoResponse> InscribirAsync(int clienteId, int claseId, InscribirDiagnosticoRequest request);
    Task<IReadOnlyList<InscripcionDiagnosticoResponse>> ListarMiasAsync(int clienteId);
    Task<InscripcionDiagnosticoResponse> ConfirmarAsync(int clienteId, int inscripcionId);
    Task CancelarAsync(int clienteId, int inscripcionId);
}
