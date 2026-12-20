namespace Lex.Api.Features.Diagnosticos;

public interface IInscripcionDiagnosticoService
{
    Task<InscripcionDiagnosticoResponse> InscribirAsync(int clienteId, int claseId, InscribirDiagnosticoRequest request);
    Task<IReadOnlyList<InscripcionDiagnosticoResponse>> ListarMiasAsync(int clienteId);
}
