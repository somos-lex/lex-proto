using System.Net;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas.Canales;
using Lex.Api.Features.Materias;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Tests.Colas;

// Ticket 02: alta/edicion/activacion de canales (Admin) y listado publico con la CANTIDAD de
// entradas Esperando de cada lado. Anotarse y emparejar quedan fuera de alcance (tickets
// siguientes), asi que las entradas de los tests de conteo se insertan directo contra la base
// (ConDbAsync), igual que ModeloColasTests.
[Collection(ApiCollection.Nombre)]
public class CanalControllerTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public CanalControllerTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private async Task<MateriaResponse> MateriaSemillaAsync() =>
        await _api.MateriaAsync("Odontología", "Periodoncia");

    // Materia nueva y activa, creada por el mismo endpoint de Admin que usa el front: evita
    // chocar con el nombre unico (materia_id, nombre) de otros tests sobre la materia semilla.
    private async Task<MateriaResponse> MateriaPropiaAsync(Actor admin, int? carreraId = null)
    {
        var carrera = carreraId ?? (await MateriaSemillaAsync()).CarreraId;
        return await ApiCliente.LeerAsync<MateriaResponse>(
            await _api.PostAsync("/api/materias", admin.Token, new
            {
                nombre = $"Materia de prueba {Guid.NewGuid():N}",
                carreraId = carrera,
                anioMinimo = 1
            }), HttpStatusCode.Created);
    }

    private static EntradaCola NuevaEntradaEstudiante(int canalId, int estudianteId, EstadoEntradaCola estado) => new()
    {
        CanalId = canalId,
        Lado = LadoEntradaCola.Estudiante,
        EstudianteId = estudianteId,
        Estado = estado,
        FechaIngreso = DateTime.UtcNow,
        VenceEn = DateTime.UtcNow.AddDays(45),
        Lugar = "Clínica de la Facultad, box 3"
    };

    private static EntradaCola NuevaEntradaPaciente(int canalId, int clienteId, int pacienteId, EstadoEntradaCola estado) => new()
    {
        CanalId = canalId,
        Lado = LadoEntradaCola.Paciente,
        ClienteId = clienteId,
        PacienteId = pacienteId,
        Estado = estado,
        FechaIngreso = DateTime.UtcNow,
        VenceEn = DateTime.UtcNow.AddDays(45),
        RequisitosAceptados = true,
        FechaAceptacionRequisitos = DateTime.UtcNow
    };

    // --- Alta ------------------------------------------------------------------------

    [Fact]
    public async Task Admin_crea_un_canal_valido()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);

        var canal = await _api.CrearCanalOkAsync(
            admin, materia.Id, "Extracción de muela", TipoPaciente.Humano,
            duracionMinutos: 90, requisitosPrevios: "Traer estudios previos si los tiene.");

        Assert.Equal(materia.Id, canal.MateriaId);
        Assert.Equal(materia.CarreraId, canal.CarreraId);
        Assert.Equal("Extracción de muela", canal.Nombre);
        Assert.Equal(TipoPaciente.Humano, canal.TipoPaciente);
        Assert.Equal(90, canal.DuracionMinutos);
        Assert.Equal("Traer estudios previos si los tiene.", canal.RequisitosPrevios);
        Assert.True(canal.Activo);
        Assert.Equal(0, canal.EstudiantesEsperando);
        Assert.Equal(0, canal.PacientesEsperando);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(481)]
    public async Task Duracion_fuera_de_rango_da_400(int duracionMinutos)
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);

        await ApiCliente.AssertStatusAsync(
            await _api.CrearCanalAsync(admin, materia.Id, "Canal de prueba", TipoPaciente.Humano, duracionMinutos),
            HttpStatusCode.BadRequest);
    }

    // --- Edicion -----------------------------------------------------------------------

    [Fact]
    public async Task Admin_edita_un_canal()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);
        var canal = await _api.CrearCanalOkAsync(admin, materia.Id, "Canal original", TipoPaciente.Humano, 60);

        var editado = await ApiCliente.LeerAsync<CanalResponse>(
            await _api.ActualizarCanalAsync(admin, canal.Id, "Canal editado", TipoPaciente.Animal, 120, "Requisitos nuevos"));

        Assert.Equal("Canal editado", editado.Nombre);
        Assert.Equal(TipoPaciente.Animal, editado.TipoPaciente);
        Assert.Equal(120, editado.DuracionMinutos);
        Assert.Equal("Requisitos nuevos", editado.RequisitosPrevios);
        // La materia no se edita: la misma que al crear.
        Assert.Equal(materia.Id, editado.MateriaId);
    }

    [Fact]
    public async Task Editar_un_canal_inexistente_da_404()
    {
        var admin = await _api.AdminAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.ActualizarCanalAsync(admin, 999_999, "Nombre", TipoPaciente.Humano, 60),
            HttpStatusCode.NotFound);
    }

    // --- Nombre unico dentro de la materia ----------------------------------------------

    [Fact]
    public async Task Nombre_duplicado_en_la_misma_materia_da_400()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);
        await _api.CrearCanalOkAsync(admin, materia.Id, "Extracción de muela", TipoPaciente.Humano);

        var respuesta = await _api.CrearCanalAsync(admin, materia.Id, "Extracción de muela", TipoPaciente.Humano);

        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        using var json = System.Text.Json.JsonDocument.Parse(cuerpo);
        var error = json.RootElement.GetProperty("error").GetString();
        Assert.Contains("Extracción de muela", error);
    }

    [Fact]
    public async Task Mismo_nombre_en_materias_distintas_no_choca()
    {
        var admin = await _api.AdminAsync();
        var primeraMateria = await MateriaPropiaAsync(admin);
        var segundaMateria = await MateriaPropiaAsync(admin);

        await _api.CrearCanalOkAsync(admin, primeraMateria.Id, "Mismo nombre", TipoPaciente.Humano);
        var segundo = await _api.CrearCanalOkAsync(admin, segundaMateria.Id, "Mismo nombre", TipoPaciente.Humano);

        Assert.Equal("Mismo nombre", segundo.Nombre);
    }

    // --- Materia inactiva ----------------------------------------------------------------

    [Fact]
    public async Task Crear_canal_con_materia_inactiva_da_400()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync($"/api/materias/{materia.Id}/desactivar", admin.Token, new { }),
            HttpStatusCode.OK);

        await ApiCliente.AssertStatusAsync(
            await _api.CrearCanalAsync(admin, materia.Id, "Canal sobre materia inactiva", TipoPaciente.Humano),
            HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Crear_canal_con_materia_inexistente_da_400()
    {
        var admin = await _api.AdminAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.CrearCanalAsync(admin, 999_999, "Canal huérfano", TipoPaciente.Humano),
            HttpStatusCode.BadRequest);
    }

    // --- Acceso ---------------------------------------------------------------------------

    [Fact]
    public async Task Crear_canal_sin_ser_admin_da_403()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);
        var cliente = await _api.RegistrarClienteAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.CrearCanalAsync(cliente, materia.Id, "Canal de un no-admin", TipoPaciente.Humano),
            HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Crear_canal_sin_token_da_401()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);

        var respuesta = await _api.PostAsync("/api/canales", token: null, body: new
        {
            materiaId = materia.Id,
            nombre = "Canal anonimo",
            tipoPaciente = "Humano",
            duracionMinutos = 60
        });

        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Activar_y_desactivar_sin_ser_admin_da_403()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);
        var canal = await _api.CrearCanalOkAsync(admin, materia.Id, "Canal protegido", TipoPaciente.Humano);
        var cliente = await _api.RegistrarClienteAsync();

        await ApiCliente.AssertStatusAsync(await _api.DesactivarCanalAsync(cliente, canal.Id), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(await _api.ActivarCanalAsync(cliente, canal.Id), HttpStatusCode.Forbidden);
    }

    // --- Canal inactivo oculto al publico --------------------------------------------------

    [Fact]
    public async Task Canal_inactivo_da_404_en_el_detalle_publico_pero_admin_lo_ve_con_incluirInactivos()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);
        var canal = await _api.CrearCanalOkAsync(admin, materia.Id, "Canal a desactivar", TipoPaciente.Humano);

        await ApiCliente.AssertStatusAsync(
            await _api.DesactivarCanalAsync(admin, canal.Id), HttpStatusCode.OK);

        await ApiCliente.AssertStatusAsync(
            await _api.ObtenerCanalAsync(canal.Id), HttpStatusCode.NotFound);

        var paraAdmin = await ApiCliente.LeerAsync<CanalResponse>(
            await _api.ObtenerCanalAsync(canal.Id, incluirInactivos: true, token: admin.Token));
        Assert.False(paraAdmin.Activo);

        // incluirInactivos lo pide cualquiera, pero solo rige si el token es de Admin.
        var cliente = await _api.RegistrarClienteAsync();
        await ApiCliente.AssertStatusAsync(
            await _api.ObtenerCanalAsync(canal.Id, incluirInactivos: true, token: cliente.Token),
            HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Canal_inactivo_no_aparece_en_el_listado_publico()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);
        var canal = await _api.CrearCanalOkAsync(admin, materia.Id, "Canal que se desactiva", TipoPaciente.Humano);
        await ApiCliente.AssertStatusAsync(await _api.DesactivarCanalAsync(admin, canal.Id), HttpStatusCode.OK);

        var publico = await ApiCliente.LeerAsync<List<CanalResponse>>(
            await _api.ListarCanalesAsync(carreraId: materia.CarreraId));
        Assert.DoesNotContain(publico, c => c.Id == canal.Id);

        var paraAdmin = await ApiCliente.LeerAsync<List<CanalResponse>>(
            await _api.ListarCanalesAsync(carreraId: materia.CarreraId, incluirInactivos: true, token: admin.Token));
        Assert.Contains(paraAdmin, c => c.Id == canal.Id);
    }

    [Fact]
    public async Task Listado_filtra_por_carreraId()
    {
        var admin = await _api.AdminAsync();
        var materiaSemilla = await MateriaSemillaAsync();

        // La materia del canal tiene que ser de una carrera distinta a la de la materia semilla.
        var otraCarreraId = 0;
        await _factory.ConDbAsync(async db =>
        {
            otraCarreraId = await db.Set<Materia>()
                .Where(m => m.CarreraId != materiaSemilla.CarreraId)
                .Select(m => m.CarreraId)
                .FirstAsync();
        });
        var materia = await MateriaPropiaAsync(admin, otraCarreraId);
        var canal = await _api.CrearCanalOkAsync(admin, materia.Id, "Canal de otra carrera", TipoPaciente.Humano);

        var deOtraCarrera = await ApiCliente.LeerAsync<List<CanalResponse>>(
            await _api.ListarCanalesAsync(carreraId: materiaSemilla.CarreraId));
        Assert.DoesNotContain(deOtraCarrera, c => c.Id == canal.Id);

        var deLaSuya = await ApiCliente.LeerAsync<List<CanalResponse>>(
            await _api.ListarCanalesAsync(carreraId: materia.CarreraId));
        Assert.Contains(deLaSuya, c => c.Id == canal.Id);
    }

    // --- Conteos ----------------------------------------------------------------------------

    [Fact]
    public async Task El_detalle_cuenta_solo_entradas_Esperando_de_cada_lado()
    {
        var admin = await _api.AdminAsync();
        var materia = await MateriaPropiaAsync(admin);
        var canal = await _api.CrearCanalOkAsync(admin, materia.Id, "Canal con cola", TipoPaciente.Humano);

        var estudianteEsperando1 = await _api.EstudianteVerificadoAsync(materia.CarreraId, anioCursado: 5);
        var estudianteEsperando2 = await _api.EstudianteVerificadoAsync(materia.CarreraId, anioCursado: 5);
        var estudianteEnPropuesta = await _api.EstudianteVerificadoAsync(materia.CarreraId, anioCursado: 5);
        var estudianteCancelado = await _api.EstudianteVerificadoAsync(materia.CarreraId, anioCursado: 5);

        var clientePacienteEsperando = await _api.RegistrarClienteAsync();
        var pacienteEsperando = await _api.CrearPacienteAsync(clientePacienteEsperando, TipoPaciente.Humano);
        var clientePacienteEmparejado = await _api.RegistrarClienteAsync();
        var pacienteEmparejado = await _api.CrearPacienteAsync(clientePacienteEmparejado, TipoPaciente.Humano);

        await _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.AddRange(
                NuevaEntradaEstudiante(canal.Id, estudianteEsperando1.UsuarioId, EstadoEntradaCola.Esperando),
                NuevaEntradaEstudiante(canal.Id, estudianteEsperando2.UsuarioId, EstadoEntradaCola.Esperando),
                NuevaEntradaEstudiante(canal.Id, estudianteEnPropuesta.UsuarioId, EstadoEntradaCola.EnPropuesta),
                NuevaEntradaEstudiante(canal.Id, estudianteCancelado.UsuarioId, EstadoEntradaCola.Cancelada),
                NuevaEntradaPaciente(canal.Id, clientePacienteEsperando.UsuarioId, pacienteEsperando.Id, EstadoEntradaCola.Esperando),
                NuevaEntradaPaciente(canal.Id, clientePacienteEmparejado.UsuarioId, pacienteEmparejado.Id, EstadoEntradaCola.Emparejada));
            await db.SaveChangesAsync();
        });

        var detalle = await ApiCliente.LeerAsync<CanalResponse>(await _api.ObtenerCanalAsync(canal.Id));
        Assert.Equal(2, detalle.EstudiantesEsperando);
        Assert.Equal(1, detalle.PacientesEsperando);

        var listado = await ApiCliente.LeerAsync<List<CanalResponse>>(
            await _api.ListarCanalesAsync(carreraId: materia.CarreraId));
        var enListado = listado.Single(c => c.Id == canal.Id);
        Assert.Equal(2, enListado.EstudiantesEsperando);
        Assert.Equal(1, enListado.PacientesEsperando);
    }
}
