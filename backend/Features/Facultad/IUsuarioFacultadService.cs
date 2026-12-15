namespace Lex.Api.Features.Facultad;

public interface IUsuarioFacultadService
{
    Task<UsuarioFacultadCreadoResponse> CrearAsync(CrearUsuarioFacultadRequest request);
    Task<List<UsuarioFacultadResponse>> ListarAsync();
    Task CambiarActivoAsync(int usuarioId, bool activo);
}
