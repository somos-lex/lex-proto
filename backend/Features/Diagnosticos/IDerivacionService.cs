namespace Lex.Api.Features.Diagnosticos;

public interface IDerivacionService
{
    Task<ResultadoDiagnosticoResponse> RegistrarResultadoAsync(int inscripcionId, RegistrarResultadoRequest request);
    Task<IReadOnlyList<DerivacionResponse>> ListarMiasAsync(int clienteId);
    Task<IReadOnlyList<DerivadoCanalResponse>> ListarDeCanalAsync(int canalId);
}
