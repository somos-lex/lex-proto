namespace Lex.Api.Features.Colas.Entradas;

public interface IEntradaService
{
    Task<EntradaResponse> AnotarseEstudianteAsync(int estudianteId, int canalId, AnotarseEstudianteRequest request);
    Task<EntradaResponse> AnotarsePacienteAsync(int clienteId, int canalId, AnotarsePacienteRequest request);
    Task<IReadOnlyList<EntradaResponse>> ListarMiasAsync(int usuarioId);
    Task<EntradaResponse> ActualizarFranjasAsync(int usuarioId, int idEntrada, ActualizarFranjasRequest request);
    Task<EntradaResponse> RenovarAsync(int usuarioId, int idEntrada);
    Task<EntradaResponse> CancelarAsync(int usuarioId, int idEntrada);
}
