using System.Net;
using Lex.Api.Features.Facultad;
using Lex.Api.Tests.Infra;

namespace Lex.Api.Tests.Auth;

// PUT /api/auth/password: cada usuario cambia su propia contraseña, con cualquier rol.
[Collection(ApiCollection.Nombre)]
public class CambiarPasswordTests
{
    private const string Ruta = "/api/auth/password";
    private const string Nueva = "OtraClave5678";

    private readonly ApiCliente _api;

    public CambiarPasswordTests(LexApiFactory factory)
    {
        _api = new ApiCliente(factory);
    }

    private async Task<(Actor Admin, Actor Facultad, string Email)> CuentaFacultadAsync()
    {
        var admin = await _api.AdminAsync();
        var email = $"{Guid.NewGuid():N}@facultad.tests.lex";
        await ApiCliente.LeerAsync<UsuarioFacultadCreadoResponse>(
            await _api.CrearUsuarioFacultadAsync(admin, email), HttpStatusCode.Created);
        return (admin, await _api.LoginAsync(email, ApiCliente.PasswordFacultad), email);
    }

    private Task<HttpResponseMessage> CambiarAsync(string? token, string? actual, string? nueva) =>
        _api.PutAsync(Ruta, token, new { passwordActual = actual, passwordNueva = nueva });

    private Task<HttpResponseMessage> LoginCrudoAsync(string email, string password) =>
        _api.PostAsync("/api/auth/login", body: new { email, password });

    [Fact]
    public async Task La_cuenta_de_facultad_cambia_su_contrasena_inicial_y_solo_entra_con_la_nueva()
    {
        var (_, facultad, email) = await CuentaFacultadAsync();

        await ApiCliente.AssertStatusAsync(
            await CambiarAsync(facultad.Token, ApiCliente.PasswordFacultad, Nueva), HttpStatusCode.NoContent);

        await ApiCliente.AssertStatusAsync(
            await LoginCrudoAsync(email, ApiCliente.PasswordFacultad), HttpStatusCode.Unauthorized);
        await _api.LoginAsync(email, Nueva);
    }

    [Fact]
    public async Task Un_cliente_tambien_puede_cambiarla_y_no_afecta_a_otra_cuenta()
    {
        var (_, _, emailAjeno) = await CuentaFacultadAsync();
        var cliente = await _api.RegistrarClienteAsync();

        await ApiCliente.AssertStatusAsync(
            await CambiarAsync(cliente.Token, "Tests1234", Nueva), HttpStatusCode.NoContent);

        await _api.LoginAsync(emailAjeno, ApiCliente.PasswordFacultad);
    }

    [Fact]
    public async Task Con_la_actual_incorrecta_responde_400_y_no_la_cambia()
    {
        var (_, facultad, email) = await CuentaFacultadAsync();

        var error = await ApiCliente.LeerJsonAsync(
            await CambiarAsync(facultad.Token, "NoEsEsta999", Nueva), HttpStatusCode.BadRequest);

        Assert.Equal("Tu contraseña actual no es correcta.", error.GetProperty("error").GetString());
        await _api.LoginAsync(email, ApiCliente.PasswordFacultad);
    }

    [Theory]
    [InlineData(ApiCliente.PasswordFacultad, "12345")]
    [InlineData(ApiCliente.PasswordFacultad, null)]
    [InlineData(null, Nueva)]
    [InlineData(ApiCliente.PasswordFacultad, ApiCliente.PasswordFacultad)]
    public async Task Datos_invalidos_responden_400_y_no_la_cambian(string? actual, string? nueva)
    {
        var (_, facultad, email) = await CuentaFacultadAsync();

        await ApiCliente.AssertStatusAsync(
            await CambiarAsync(facultad.Token, actual, nueva), HttpStatusCode.BadRequest);
        await _api.LoginAsync(email, ApiCliente.PasswordFacultad);
    }

    [Fact]
    public async Task Sin_sesion_responde_401()
    {
        await ApiCliente.AssertStatusAsync(
            await CambiarAsync(null, ApiCliente.PasswordFacultad, Nueva), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Una_cuenta_dada_de_baja_no_puede_cambiarla_aunque_su_token_siga_vigente()
    {
        var (admin, facultad, _) = await CuentaFacultadAsync();
        await ApiCliente.AssertStatusAsync(
            await _api.PutAsync($"/api/admin/facultad/usuarios/{facultad.UsuarioId}/activo", admin.Token, new { activo = false }),
            HttpStatusCode.NoContent);

        await ApiCliente.AssertStatusAsync(
            await CambiarAsync(facultad.Token, ApiCliente.PasswordFacultad, Nueva), HttpStatusCode.Unauthorized);
    }
}
