using System.Net;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas.Admin;
using Lex.Api.Features.Colas.Canales;
using Lex.Api.Tests.Infra;

namespace Lex.Api.Tests.Facultad;

// ODO-01: que puede y que no puede cada rol. AdminFacultad comparte con Admin los canales y
// la administracion de colas; verificaciones, materias, ingresos y demo quedan solo para Admin.
// El alta de cuentas de facultad (tambien solo Admin) se prueba en UsuarioFacultadTests.
[Collection(ApiCollection.Nombre)]
public class PermisosAdminFacultadTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public PermisosAdminFacultadTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private async Task<Actor> ActorConRolAsync(string rol) => rol switch
    {
        "Admin" => await _api.AdminAsync(),
        "AdminFacultad" => await _api.AdminFacultadAsync(),
        "Cliente" => await _api.RegistrarClienteAsync(),
        "Estudiante" => (await _api.RegistrarEstudianteAsync(await _api.CarreraVerificableAsync(), 3)).Estudiante,
        _ => throw new ArgumentOutOfRangeException(nameof(rol))
    };

    private async Task<CanalResponse> CrearCanalAsync(Actor actor)
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        return await _api.CrearCanalOkAsync(actor, materia.Id, $"Canal {Guid.NewGuid():N}", TipoPaciente.Humano);
    }

    private Task<HttpResponseMessage> EnviarAsync(string metodo, string url, string? token) => metodo switch
    {
        "GET" => _api.GetAsync(url, token),
        "POST" => _api.PostAsync(url, token, new { }),
        "PUT" => _api.PutAsync(url, token, new { }),
        _ => throw new ArgumentOutOfRangeException(nameof(metodo))
    };

    // --- Lo que comparten Admin y AdminFacultad -------------------------------------

    [Theory]
    [InlineData("Admin")]
    [InlineData("AdminFacultad")]
    public async Task Puede_crear_editar_dar_de_baja_y_reactivar_canales(string rol)
    {
        var actor = await ActorConRolAsync(rol);
        var canal = await CrearCanalAsync(actor);

        var nombreNuevo = $"Editado {Guid.NewGuid():N}";
        var editado = await ApiCliente.LeerAsync<CanalResponse>(
            await _api.ActualizarCanalAsync(actor, canal.Id, nombreNuevo, TipoPaciente.Humano, 90));
        Assert.Equal(nombreNuevo, editado.Nombre);
        Assert.Equal(90, editado.DuracionMinutos);

        var inactivo = await ApiCliente.LeerAsync<CanalResponse>(await _api.DesactivarCanalAsync(actor, canal.Id));
        Assert.False(inactivo.Activo);

        var reactivado = await ApiCliente.LeerAsync<CanalResponse>(await _api.ActivarCanalAsync(actor, canal.Id));
        Assert.True(reactivado.Activo);
    }

    [Theory]
    [InlineData("Admin", true)]
    [InlineData("AdminFacultad", true)]
    [InlineData("Cliente", false)]
    [InlineData("Estudiante", false)]
    public async Task Los_canales_inactivos_solo_los_ven_Admin_y_AdminFacultad(string rol, bool losVe)
    {
        var admin = await _api.AdminAsync();
        var canal = await CrearCanalAsync(admin);
        await ApiCliente.AssertStatusAsync(await _api.DesactivarCanalAsync(admin, canal.Id), HttpStatusCode.OK);
        var actor = await ActorConRolAsync(rol);

        var lista = await ApiCliente.LeerAsync<List<CanalResponse>>(
            await _api.ListarCanalesAsync(incluirInactivos: true, token: actor.Token));
        Assert.Equal(losVe, lista.Any(c => c.Id == canal.Id));
        await ApiCliente.AssertStatusAsync(
            await _api.ObtenerCanalAsync(canal.Id, incluirInactivos: true, token: actor.Token),
            losVe ? HttpStatusCode.OK : HttpStatusCode.NotFound);

        // Sin pedirlos no aparecen para nadie.
        var sinPedirlos = await ApiCliente.LeerAsync<List<CanalResponse>>(
            await _api.ListarCanalesAsync(token: actor.Token));
        Assert.DoesNotContain(sinPedirlos, c => c.Id == canal.Id);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("AdminFacultad")]
    public async Task Puede_ver_plantones_suspensiones_y_por_avisar(string rol)
    {
        var actor = await ActorConRolAsync(rol);

        foreach (var url in new[]
                 {
                     "/api/admin/colas/plantones", "/api/admin/colas/suspensiones", "/api/admin/colas/por-avisar"
                 })
            await ApiCliente.AssertStatusAsync(await _api.GetAsync(url, actor.Token), HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("AdminFacultad")]
    public async Task Puede_levantar_una_suspension_y_queda_registrado_quien_lo_hizo(string rol)
    {
        var actor = await ActorConRolAsync(rol);
        var canal = await CrearCanalAsync(actor);
        var cliente = await _api.RegistrarClienteAsync();
        var suspension = new SuspensionCanal
        {
            UsuarioId = cliente.UsuarioId,
            CanalId = canal.Id,
            FechaCreacion = DateTime.UtcNow.AddDays(-1),
            Hasta = DateTime.UtcNow.AddDays(29)
        };
        await _factory.ConDbAsync(async db =>
        {
            db.SuspensionesCanal.Add(suspension);
            await db.SaveChangesAsync();
        });

        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync($"/api/admin/suspensiones/{suspension.Id}/levantar", actor.Token, new { }),
            HttpStatusCode.OK);

        var lista = await ApiCliente.LeerAsync<SuspensionesPaginadasResponse>(await _api.GetAsync(
            $"/api/admin/colas/suspensiones?usuarioId={cliente.UsuarioId}&soloVigentes=false", actor.Token));
        var levantada = Assert.Single(lista.Items);
        Assert.False(levantada.Vigente);
        Assert.Equal(actor.UsuarioId, levantada.LevantadaPorUsuarioId);
    }

    // La autorizacion corre antes que la accion: no hace falta que el id exista.
    public static TheoryData<string, string> EndpointsCompartidos => new()
    {
        { "POST", "/api/canales" },
        { "PUT", "/api/canales/1" },
        { "POST", "/api/canales/1/desactivar" },
        { "POST", "/api/canales/1/activar" },
        { "GET", "/api/admin/colas/plantones" },
        { "GET", "/api/admin/colas/suspensiones" },
        { "POST", "/api/admin/suspensiones/1/levantar" },
        { "GET", "/api/admin/colas/por-avisar" }
    };

    [Theory]
    [MemberData(nameof(EndpointsCompartidos))]
    public async Task Canales_y_colas_dan_403_a_Cliente_y_Estudiante_y_401_sin_sesion(string metodo, string url)
    {
        await ApiCliente.AssertStatusAsync(await EnviarAsync(metodo, url, token: null), HttpStatusCode.Unauthorized);

        foreach (var rol in new[] { "Cliente", "Estudiante" })
            await ApiCliente.AssertStatusAsync(
                await EnviarAsync(metodo, url, (await ActorConRolAsync(rol)).Token), HttpStatusCode.Forbidden);
    }

    // --- Lo que queda solo para Admin ------------------------------------------------

    public static TheoryData<string, string> EndpointsSoloAdmin => new()
    {
        { "GET", "/api/admin/verificaciones/pendientes" },
        { "POST", "/api/admin/verificaciones/1/1/aprobar" },
        { "POST", "/api/admin/verificaciones/1/1/rechazar" },
        { "POST", "/api/materias" },
        { "PUT", "/api/materias/1" },
        { "POST", "/api/materias/1/desactivar" },
        { "POST", "/api/materias/1/activar" },
        { "GET", "/api/admin/ingresos" },
        { "POST", "/api/admin/trabajos/1/resolver-disputa" },
        { "POST", "/api/demo/seed" },
        { "POST", "/api/demo/reset" }
    };

    [Theory]
    [MemberData(nameof(EndpointsSoloAdmin))]
    public async Task Lo_reservado_a_Admin_da_403_a_los_demas_roles(string metodo, string url)
    {
        foreach (var rol in new[] { "AdminFacultad", "Cliente", "Estudiante" })
            await ApiCliente.AssertStatusAsync(
                await EnviarAsync(metodo, url, (await ActorConRolAsync(rol)).Token), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Admin_conserva_verificaciones_materias_e_ingresos()
    {
        var admin = await _api.AdminAsync();
        var carreraId = await _api.CarreraVerificableAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync("/api/admin/verificaciones/pendientes", admin.Token), HttpStatusCode.OK);
        await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 3);
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync("/api/materias", admin.Token,
                new { nombre = $"Materia {Guid.NewGuid():N}", carreraId, anioMinimo = 1 }),
            HttpStatusCode.Created);
        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync("/api/admin/ingresos", admin.Token), HttpStatusCode.OK);
    }
}
