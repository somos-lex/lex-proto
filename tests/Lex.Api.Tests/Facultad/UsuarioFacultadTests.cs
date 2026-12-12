using System.Net;
using System.Text.Json;
using Lex.Api.Features.Auth;
using Lex.Api.Features.Facultad;
using Lex.Api.Tests.Infra;
using Microsoft.Extensions.Configuration;

namespace Lex.Api.Tests.Facultad;

// ODO-01: alta, listado y baja de cuentas de facultad (rol AdminFacultad). Solo Admin de
// LEX, detras del interruptor Facultad:Habilitado.
[Collection(ApiCollection.Nombre)]
public class UsuarioFacultadTests
{
    private const string Ruta = "/api/admin/facultad/usuarios";

    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public UsuarioFacultadTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private static string EmailNuevo() => $"{Guid.NewGuid():N}@facultad.tests.lex";

    // --- Alta ---------------------------------------------------------------------

    [Fact]
    public async Task Admin_crea_una_cuenta_de_facultad_que_inicia_sesion_con_el_rol_AdminFacultad()
    {
        var admin = await _api.AdminAsync();
        var email = EmailNuevo();

        var creada = await ApiCliente.LeerAsync<UsuarioFacultadCreadoResponse>(
            await _api.CrearUsuarioFacultadAsync(admin, email, "Cátedra de Cirugía Bucal", "3794000000"),
            HttpStatusCode.Created);

        Assert.True(creada.UsuarioId > 0);
        Assert.Equal(email, creada.Email);
        Assert.Equal("Cátedra de Cirugía Bucal", creada.NombreCompleto);
        Assert.Equal(new[] { "AdminFacultad" }, creada.Roles);

        // El login devuelve el rol en usuario.roles, como espera el frontend.
        var login = await ApiCliente.LeerAsync<AuthResponse>(await _api.PostAsync("/api/auth/login",
            body: new { email, password = ApiCliente.PasswordFacultad }));
        Assert.Equal(new[] { "AdminFacultad" }, login.Usuario.Roles);
        Assert.Null(login.Usuario.TipoCliente);

        // /api/perfil/yo lee los roles de la base: sin perfil de cliente ni de estudiante.
        var yo = await ApiCliente.LeerJsonAsync(await _api.GetAsync("/api/perfil/yo", login.Token));
        Assert.Equal(new[] { "AdminFacultad" },
            yo.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToArray());
        Assert.False(yo.GetProperty("esEstudiante").GetBoolean());
        Assert.False(yo.GetProperty("puedeActivarEstudiante").GetBoolean());
    }

    [Fact]
    public async Task El_telefono_es_opcional()
    {
        var admin = await _api.AdminAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.CrearUsuarioFacultadAsync(admin, EmailNuevo(), telefono: null), HttpStatusCode.Created);
    }

    [Fact]
    public async Task Email_repetido_responde_400_con_mensaje_en_espanol()
    {
        var admin = await _api.AdminAsync();
        var email = EmailNuevo();
        await ApiCliente.AssertStatusAsync(await _api.CrearUsuarioFacultadAsync(admin, email), HttpStatusCode.Created);

        var repetido = await ApiCliente.LeerJsonAsync(
            await _api.CrearUsuarioFacultadAsync(admin, email), HttpStatusCode.BadRequest);

        Assert.Contains("Ya existe una cuenta", repetido.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Email_de_un_cliente_existente_tambien_responde_400()
    {
        var admin = await _api.AdminAsync();
        var email = EmailNuevo();
        await ApiCliente.AssertStatusAsync(await _api.PostAsync("/api/auth/register", body: new
        {
            email,
            password = "Tests1234",
            nombreCompleto = "Cliente de Prueba",
            tipoRegistro = "ClienteParticular"
        }), HttpStatusCode.Created);

        await ApiCliente.AssertStatusAsync(
            await _api.CrearUsuarioFacultadAsync(admin, email), HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("no-es-un-email", "Cátedra", "Facultad1234")]
    [InlineData("valido@facultad.tests.lex", "", "Facultad1234")]
    [InlineData("valido@facultad.tests.lex", "Cátedra", "123")]
    public async Task Datos_invalidos_responden_400(string email, string nombre, string password)
    {
        var admin = await _api.AdminAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.CrearUsuarioFacultadAsync(admin, email, nombre, passwordInicial: password),
            HttpStatusCode.BadRequest);
    }

    // --- Listado ------------------------------------------------------------------

    [Fact]
    public async Task El_listado_trae_solo_cuentas_de_facultad_activas_e_inactivas()
    {
        var admin = await _api.AdminAsync();
        var cirugia = await _api.AdminFacultadAsync("Cátedra de Cirugía Bucal");
        var protesis = await _api.AdminFacultadAsync("Cátedra de Prótesis");
        var cliente = await _api.RegistrarClienteAsync();
        await ApiCliente.AssertStatusAsync(
            await _api.PutAsync($"{Ruta}/{protesis.UsuarioId}/activo", admin.Token, new { activo = false }),
            HttpStatusCode.NoContent);

        var lista = await ApiCliente.LeerAsync<List<UsuarioFacultadResponse>>(await _api.GetAsync(Ruta, admin.Token));

        Assert.Contains(lista, u => u.UsuarioId == cirugia.UsuarioId && u.Activo);
        Assert.Contains(lista, u => u.UsuarioId == protesis.UsuarioId && !u.Activo);
        Assert.DoesNotContain(lista, u => u.UsuarioId == cliente.UsuarioId);
        Assert.DoesNotContain(lista, u => u.UsuarioId == admin.UsuarioId);
        Assert.Equal(lista.OrderBy(u => u.NombreCompleto, StringComparer.Ordinal).ThenBy(u => u.UsuarioId).Select(u => u.UsuarioId),
            lista.Select(u => u.UsuarioId));
        Assert.All(lista, u => Assert.Equal(DateTimeKind.Utc, u.FechaRegistro.Kind));
    }

    // --- Baja y reactivacion --------------------------------------------------------

    [Fact]
    public async Task Dar_de_baja_impide_iniciar_sesion_y_reactivar_lo_vuelve_a_permitir()
    {
        var admin = await _api.AdminAsync();
        var email = EmailNuevo();
        var creada = await ApiCliente.LeerAsync<UsuarioFacultadCreadoResponse>(
            await _api.CrearUsuarioFacultadAsync(admin, email), HttpStatusCode.Created);

        await ApiCliente.AssertStatusAsync(
            await _api.PutAsync($"{Ruta}/{creada.UsuarioId}/activo", admin.Token, new { activo = false }),
            HttpStatusCode.NoContent);
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync("/api/auth/login", body: new { email, password = ApiCliente.PasswordFacultad }),
            HttpStatusCode.Unauthorized);

        await ApiCliente.AssertStatusAsync(
            await _api.PutAsync($"{Ruta}/{creada.UsuarioId}/activo", admin.Token, new { activo = true }),
            HttpStatusCode.NoContent);
        await _api.LoginAsync(email, ApiCliente.PasswordFacultad);
    }

    [Fact]
    public async Task Cambiar_activo_de_un_usuario_que_no_es_de_facultad_responde_404()
    {
        var admin = await _api.AdminAsync();
        var cliente = await _api.RegistrarClienteAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.PutAsync($"{Ruta}/{cliente.UsuarioId}/activo", admin.Token, new { activo = false }),
            HttpStatusCode.NotFound);
        await ApiCliente.AssertStatusAsync(
            await _api.PutAsync($"{Ruta}/{admin.UsuarioId}/activo", admin.Token, new { activo = false }),
            HttpStatusCode.NotFound);
        await ApiCliente.AssertStatusAsync(
            await _api.PutAsync($"{Ruta}/999999/activo", admin.Token, new { activo = false }),
            HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cambiar_activo_sin_el_campo_activo_responde_400()
    {
        var admin = await _api.AdminAsync();
        var facultad = await _api.AdminFacultadAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.PutAsync($"{Ruta}/{facultad.UsuarioId}/activo", admin.Token, new { }),
            HttpStatusCode.BadRequest);
    }

    // --- Permisos: solo Admin -------------------------------------------------------

    public static TheoryData<string> RolesSinPermiso => new() { "AdminFacultad", "Cliente", "Estudiante" };

    private async Task<Actor> ActorConRolAsync(string rol) => rol switch
    {
        "AdminFacultad" => await _api.AdminFacultadAsync(),
        "Cliente" => await _api.RegistrarClienteAsync(),
        "Estudiante" => (await _api.RegistrarEstudianteAsync(await _api.CarreraVerificableAsync(), 3)).Estudiante,
        _ => throw new ArgumentOutOfRangeException(nameof(rol))
    };

    [Theory]
    [MemberData(nameof(RolesSinPermiso))]
    public async Task Los_endpoints_de_cuentas_de_facultad_dan_403_a_quien_no_es_Admin(string rol)
    {
        var actor = await ActorConRolAsync(rol);
        var facultad = await _api.AdminFacultadAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.CrearUsuarioFacultadAsync(actor, EmailNuevo()), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync(Ruta, actor.Token), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(
            await _api.PutAsync($"{Ruta}/{facultad.UsuarioId}/activo", actor.Token, new { activo = false }),
            HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Sin_sesion_los_endpoints_de_cuentas_de_facultad_dan_401()
    {
        await ApiCliente.AssertStatusAsync(await _api.GetAsync(Ruta), HttpStatusCode.Unauthorized);
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync(Ruta, body: new { email = EmailNuevo(), nombreCompleto = "X", passwordInicial = "Facultad1234" }),
            HttpStatusCode.Unauthorized);
    }

    // --- Interruptor ----------------------------------------------------------------

    [Fact]
    public async Task Con_el_interruptor_apagado_los_endpoints_de_cuentas_responden_404()
    {
        var facultad = await _api.AdminFacultadAsync();

        using var factoryApagada = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Facultad:Habilitado"] = "false"
            })));
        using var http = factoryApagada.CreateClient();

        async Task<HttpResponseMessage> EnviarAsync(HttpMethod metodo, string url, object? body = null)
        {
            var admin = await _api.AdminAsync();
            using var request = new HttpRequestMessage(metodo, url);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", admin.Token);
            if (body is not null)
                request.Content = System.Net.Http.Json.JsonContent.Create(body, options: ApiCliente.Json);
            return await http.SendAsync(request);
        }

        await ApiCliente.AssertStatusAsync(await EnviarAsync(HttpMethod.Get, Ruta), HttpStatusCode.NotFound);
        await ApiCliente.AssertStatusAsync(await EnviarAsync(HttpMethod.Post, Ruta,
            new { email = EmailNuevo(), nombreCompleto = "Cátedra", passwordInicial = "Facultad1234" }), HttpStatusCode.NotFound);
        await ApiCliente.AssertStatusAsync(await EnviarAsync(HttpMethod.Put, $"{Ruta}/{facultad.UsuarioId}/activo",
            new { activo = false }), HttpStatusCode.NotFound);
    }
}
