using System.Net;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas.Entradas;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Tests.Colas;

// Ticket 04: alta en la cola (estudiante y paciente), franjas, vencimiento, renovacion y
// cancelacion. Todavia no hay motor de emparejamiento (ticket 05): toda entrada creada acá
// queda en Esperando o Cancelada.
[Collection(ApiCollection.Nombre)]
public class EntradaControllerTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public EntradaControllerTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private static readonly List<FranjaRequest> UnaFranjaValida =
        ApiCliente.UnaFranja(DiaSemana.Lunes, new TimeOnly(14, 0), new TimeOnly(16, 0));

    // "Periodoncia" esta sembrada con AnioMinimo = 4 (ver DbSeeder).
    private async Task<(int MateriaId, int CarreraId)> MateriaPeriodonciaAsync()
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        return (materia.Id, materia.CarreraId);
    }

    private async Task<Actor> AdminAsync() => await _api.AdminAsync();

    private async Task<Lex.Api.Features.Colas.Canales.CanalResponse> CrearCanalAsync(
        int materiaId, TipoPaciente tipoPaciente = TipoPaciente.Humano, int duracionMinutos = 60)
    {
        var admin = await AdminAsync();
        return await _api.CrearCanalOkAsync(admin, materiaId, $"Canal {Guid.NewGuid():N}", tipoPaciente, duracionMinutos);
    }

    // --- Anotarse como estudiante ---------------------------------------------------

    [Fact]
    public async Task Estudiante_habilitado_se_anota_y_aparece_en_mias()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var entrada = await _api.AnotarseEstudianteOkAsync(
            estudiante, canal.Id, "Clínica de la Facultad, box 3", UnaFranjaValida);

        Assert.Equal(canal.Id, entrada.CanalId);
        Assert.Equal(LadoEntradaCola.Estudiante, entrada.Lado);
        Assert.Equal(EstadoEntradaCola.Esperando, entrada.Estado);
        Assert.Single(entrada.Franjas);

        var mias = await _api.ListarEntradasMiasAsync(estudiante);
        Assert.Single(mias);
        Assert.Equal(entrada.Id, mias[0].Id);
    }

    [Fact]
    public async Task Estudiante_sin_anio_suficiente_da_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        // Periodoncia exige 4° año; este estudiante cursa 2°.
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 2);

        var respuesta = await _api.AnotarseEstudianteAsync(
            estudiante, canal.Id, "Clínica de la Facultad, box 3", UnaFranjaValida);

        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Estudiante_no_verificado_da_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, _) = await _api.RegistrarEstudianteAsync(carreraId, anioCursado: 5);

        var respuesta = await _api.AnotarseEstudianteAsync(
            estudiante, canal.Id, "Clínica de la Facultad, box 3", UnaFranjaValida);

        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Canal_inactivo_no_admite_entradas_nuevas()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var admin = await AdminAsync();
        await ApiCliente.AssertStatusAsync(await _api.DesactivarCanalAsync(admin, canal.Id), HttpStatusCode.OK);

        var respuesta = await _api.AnotarseEstudianteAsync(
            estudiante, canal.Id, "Clínica de la Facultad, box 3", UnaFranjaValida);

        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Anotarse_en_un_canal_inexistente_da_404()
    {
        var (_, carreraId) = await MateriaPeriodonciaAsync();
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var respuesta = await _api.AnotarseEstudianteAsync(
            estudiante, canalId: 999_999, "Clínica de la Facultad, box 3", UnaFranjaValida);

        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Estudiante_suspendido_no_puede_anotarse()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        await _factory.ConDbAsync(async db =>
        {
            db.SuspensionesCanal.Add(new SuspensionCanal
            {
                UsuarioId = estudiante.UsuarioId,
                CanalId = canal.Id,
                FechaCreacion = DateTime.UtcNow,
                Hasta = DateTime.UtcNow.AddDays(10)
            });
            await db.SaveChangesAsync();
        });

        var respuesta = await _api.AnotarseEstudianteAsync(
            estudiante, canal.Id, "Clínica de la Facultad, box 3", UnaFranjaValida);

        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
        using var json = System.Text.Json.JsonDocument.Parse(cuerpo);
        var error = json.RootElement.GetProperty("error").GetString();
        Assert.Contains("suspensión", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Segunda_entrada_activa_del_mismo_estudiante_en_el_mismo_canal_da_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box 1", UnaFranjaValida);

        var segunda = await _api.AnotarseEstudianteAsync(estudiante, canal.Id, "Box 2", UnaFranjaValida);
        await ApiCliente.AssertStatusAsync(segunda, HttpStatusCode.BadRequest);

        await _factory.ConDbAsync(async db =>
        {
            var activas = await db.EntradasCola.CountAsync(e =>
                e.CanalId == canal.Id && e.EstudianteId == estudiante.UsuarioId
                && e.Estado != EstadoEntradaCola.Cancelada);
            Assert.Equal(1, activas);
        });
    }

    [Fact]
    public async Task Dos_anotaciones_simultaneas_del_mismo_estudiante_terminan_con_una_sola_activa()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var tarea1 = _api.AnotarseEstudianteAsync(estudiante, canal.Id, "Box 1", UnaFranjaValida);
        var tarea2 = _api.AnotarseEstudianteAsync(estudiante, canal.Id, "Box 2", UnaFranjaValida);
        var resultados = await Task.WhenAll(tarea1, tarea2);

        Assert.Single(resultados, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(resultados, r => r.StatusCode == HttpStatusCode.BadRequest);

        await _factory.ConDbAsync(async db =>
        {
            var activas = await db.EntradasCola.CountAsync(e =>
                e.CanalId == canal.Id && e.EstudianteId == estudiante.UsuarioId
                && e.Estado != EstadoEntradaCola.Cancelada);
            Assert.Equal(1, activas);
        });
    }

    // --- Franjas ----------------------------------------------------------------------

    [Fact]
    public async Task Franja_mas_corta_que_la_duracion_del_canal_da_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, duracionMinutos: 60);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var franjaCorta = ApiCliente.UnaFranja(DiaSemana.Lunes, new TimeOnly(14, 0), new TimeOnly(14, 30));
        var respuesta = await _api.AnotarseEstudianteAsync(estudiante, canal.Id, "Box 1", franjaCorta);

        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Franja_con_hora_fin_menor_o_igual_a_inicio_da_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var franjaInvalida = ApiCliente.UnaFranja(DiaSemana.Lunes, new TimeOnly(16, 0), new TimeOnly(14, 0));
        var respuesta = await _api.AnotarseEstudianteAsync(estudiante, canal.Id, "Box 1", franjaInvalida);

        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Mas_de_14_franjas_da_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, duracionMinutos: 30);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var franjas = Enumerable.Range(0, 15)
            .Select(_ => new FranjaRequest(DiaSemana.Lunes, new TimeOnly(10, 0), new TimeOnly(10, 30)))
            .ToList();

        var respuesta = await _api.AnotarseEstudianteAsync(estudiante, canal.Id, "Box 1", franjas);
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Editar_franjas_de_una_entrada_propia()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var entrada = await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box 1", UnaFranjaValida);

        var nuevasFranjas = ApiCliente.UnaFranja(DiaSemana.Miercoles, new TimeOnly(9, 0), new TimeOnly(11, 0));
        var respuesta = await _api.ActualizarFranjasEntradaAsync(estudiante, entrada.Id, nuevasFranjas);
        var actualizada = await ApiCliente.LeerAsync<EntradaResponse>(respuesta);

        Assert.Single(actualizada.Franjas);
        Assert.Equal(DiaSemana.Miercoles, actualizada.Franjas[0].DiaSemana);
    }

    [Fact]
    public async Task Editar_franjas_de_una_entrada_ajena_da_404()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var otroEstudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var entrada = await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box 1", UnaFranjaValida);

        var respuesta = await _api.ActualizarFranjasEntradaAsync(otroEstudiante, entrada.Id, UnaFranjaValida);
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Editar_franjas_de_una_entrada_cancelada_da_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var entrada = await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box 1", UnaFranjaValida);
        await ApiCliente.AssertStatusAsync(await _api.CancelarEntradaAsync(estudiante, entrada.Id), HttpStatusCode.OK);

        var respuesta = await _api.ActualizarFranjasEntradaAsync(estudiante, entrada.Id, UnaFranjaValida);
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    // --- Renovacion y cancelacion -------------------------------------------------------

    [Fact]
    public async Task Renovar_extiende_la_vigencia_sin_cambiar_fecha_ingreso()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var entrada = await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box 1", UnaFranjaValida);

        var respuesta = await _api.RenovarEntradaAsync(estudiante, entrada.Id);
        var renovada = await ApiCliente.LeerAsync<EntradaResponse>(respuesta);

        Assert.Equal(entrada.FechaIngreso, renovada.FechaIngreso);
        Assert.True(renovada.VenceEn > entrada.VenceEn);
    }

    [Fact]
    public async Task Cancelar_una_entrada_propia_y_cancelarla_de_nuevo_da_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var entrada = await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box 1", UnaFranjaValida);

        var primeraCancelacion = await _api.CancelarEntradaAsync(estudiante, entrada.Id);
        var cancelada = await ApiCliente.LeerAsync<EntradaResponse>(primeraCancelacion);
        Assert.Equal(EstadoEntradaCola.Cancelada, cancelada.Estado);

        var segundaCancelacion = await _api.CancelarEntradaAsync(estudiante, entrada.Id);
        await ApiCliente.AssertStatusAsync(segundaCancelacion, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cancelar_una_entrada_ajena_da_404()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var otroEstudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var entrada = await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box 1", UnaFranjaValida);

        var respuesta = await _api.CancelarEntradaAsync(otroEstudiante, entrada.Id);
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.NotFound);
    }

    // --- Vencimiento al leer -------------------------------------------------------------

    [Fact]
    public async Task Una_entrada_vencida_se_resuelve_a_Cancelada_al_leer()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var entrada = new EntradaCola
        {
            CanalId = canal.Id,
            Lado = LadoEntradaCola.Estudiante,
            EstudianteId = estudiante.UsuarioId,
            Estado = EstadoEntradaCola.Esperando,
            FechaIngreso = DateTime.UtcNow.AddDays(-46),
            VenceEn = DateTime.UtcNow.AddDays(-1),
            Lugar = "Box vencido"
        };
        await _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(entrada);
            await db.SaveChangesAsync();
        });

        var mias = await _api.ListarEntradasMiasAsync(estudiante);
        var leida = Assert.Single(mias);
        Assert.Equal(EstadoEntradaCola.Cancelada, leida.Estado);

        await _factory.ConDbAsync(async db =>
        {
            var persistida = await db.EntradasCola.SingleAsync(e => e.Id == entrada.Id);
            Assert.Equal(EstadoEntradaCola.Cancelada, persistida.Estado);
        });
    }

    // --- Anotarse como paciente ----------------------------------------------------------

    [Fact]
    public async Task Paciente_habilitado_se_anota_y_aparece_en_mias()
    {
        var (materiaId, _) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, TipoPaciente.Humano);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);

        var entrada = await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, UnaFranjaValida);

        Assert.Equal(LadoEntradaCola.Paciente, entrada.Lado);
        Assert.Equal(EstadoEntradaCola.Esperando, entrada.Estado);
        Assert.Equal(paciente.Id, entrada.PacienteId);
        Assert.True(entrada.RequisitosAceptados);

        var mias = await _api.ListarEntradasMiasAsync(cliente);
        Assert.Single(mias);
    }

    [Fact]
    public async Task Paciente_ajeno_da_404()
    {
        var (materiaId, _) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, TipoPaciente.Humano);
        var duenio = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(duenio, TipoPaciente.Humano);
        var otroCliente = await _api.RegistrarClienteAsync();

        var respuesta = await _api.AnotarsePacienteAsync(otroCliente, canal.Id, paciente.Id, UnaFranjaValida);
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Tipo_de_paciente_incorrecto_da_400()
    {
        var (materiaId, _) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, TipoPaciente.Humano);
        var cliente = await _api.RegistrarClienteAsync();
        var mascota = await _api.CrearPacienteAsync(cliente, TipoPaciente.Animal);

        var respuesta = await _api.AnotarsePacienteAsync(cliente, canal.Id, mascota.Id, UnaFranjaValida);
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Requisitos_no_aceptados_da_400()
    {
        var (materiaId, _) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, TipoPaciente.Humano);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);

        var respuesta = await _api.AnotarsePacienteAsync(
            cliente, canal.Id, paciente.Id, UnaFranjaValida, requisitosAceptados: false);
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Dos_entradas_del_mismo_cliente_con_pacientes_distintos_en_el_mismo_canal()
    {
        var (materiaId, _) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, TipoPaciente.Humano);
        var cliente = await _api.RegistrarClienteAsync();
        var primerPaciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, "Paciente A");
        var segundoPaciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, "Paciente B");

        var primeraEntrada = await _api.AnotarsePacienteOkAsync(cliente, canal.Id, primerPaciente.Id, UnaFranjaValida);
        var segundaEntrada = await _api.AnotarsePacienteOkAsync(cliente, canal.Id, segundoPaciente.Id, UnaFranjaValida);

        Assert.NotEqual(primeraEntrada.Id, segundaEntrada.Id);

        var mias = await _api.ListarEntradasMiasAsync(cliente);
        Assert.Equal(2, mias.Count);
        Assert.All(mias, e => Assert.Equal(EstadoEntradaCola.Esperando, e.Estado));
    }

    [Fact]
    public async Task Segunda_entrada_activa_del_mismo_paciente_en_el_mismo_canal_da_400()
    {
        var (materiaId, _) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, TipoPaciente.Humano);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);

        await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, UnaFranjaValida);

        var segunda = await _api.AnotarsePacienteAsync(cliente, canal.Id, paciente.Id, UnaFranjaValida);
        await ApiCliente.AssertStatusAsync(segunda, HttpStatusCode.BadRequest);
    }
}
