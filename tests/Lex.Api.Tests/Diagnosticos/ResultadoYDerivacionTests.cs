using System.Net;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas.Canales;
using Lex.Api.Features.Diagnosticos;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Lex.Api.Tests.Diagnosticos;

// ODO-03: la facultad registra el resultado de una inscripcion Asistio; Apto deriva al
// paciente a la cola de un tipo de clase (canal). El interruptor ExigirDiagnostico frena el
// anotarse directo a la cola de un canal.
[Collection(ApiCollection.Nombre)]
public class ResultadoYDerivacionTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public ResultadoYDerivacionTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private static readonly List<Lex.Api.Features.Colas.Entradas.FranjaRequest> UnaFranja =
        ApiCliente.UnaFranja(DiaSemana.Lunes, new TimeOnly(14, 0), new TimeOnly(16, 0));

    private async Task<CanalResponse> CanalAsync(
        string carrera = "Odontología", string materia = "Periodoncia", TipoPaciente tipo = TipoPaciente.Humano)
    {
        var facultad = await _api.AdminFacultadAsync();
        var materiaId = (await _api.MateriaAsync(carrera, materia)).Id;
        return await _api.CrearCanalOkAsync(facultad, materiaId, $"Extracción {Guid.NewGuid():N}"[..20], tipo);
    }

    // Un paciente con una inscripcion Asistio en una clase de Odontologia ya empezada.
    private async Task<(Actor Cliente, int PacienteId, InscripcionDiagnosticoResponse Inscripcion)> AsistioAsync(
        string nombre = "Juan Pérez")
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = (await _api.MateriaAsync("Odontología", "Periodoncia")).CarreraId;
        var inicio = DateTime.UtcNow.AddHours(10);
        var clase = await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(
                carrera, 10, inicio: inicio, hasta: inicio.AddMinutes(-30))),
            HttpStatusCode.Created);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, nombre);
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, paciente.Id);

        await _factory.ConDbAsync(async db =>
        {
            var c = await db.ClasesDiagnostico.SingleAsync(x => x.Id == clase.Id);
            var nuevoInicio = DateTime.UtcNow.AddHours(-1);
            c.InscripcionDesde = nuevoInicio.AddDays(-10);
            c.InscripcionHasta = nuevoInicio.AddMinutes(-30);
            c.FechaHoraInicio = nuevoInicio;
            await db.SaveChangesAsync();
        });
        await ApiCliente.AssertStatusAsync(
            await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, asistio: true), HttpStatusCode.OK);
        return (cliente, paciente.Id, inscripcion);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode esperado, string mensaje)
    {
        var json = await ApiCliente.LeerJsonAsync(response, esperado);
        Assert.Equal(mensaje, json.GetProperty("error").GetString());
    }

    // --- Registrar el resultado ----------------------------------------------------------

    [Fact]
    public async Task Apto_deriva_al_paciente_a_la_cola_del_canal()
    {
        var facultad = await _api.AdminFacultadAsync();
        var canal = await CanalAsync();
        var (cliente, pacienteId, inscripcion) = await AsistioAsync("Juan Pérez");

        var respuesta = await ApiCliente.LeerAsync<ResultadoDiagnosticoResponse>(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", canal.Id,
                "Puede participar de la clase de extracción."));

        Assert.Equal(inscripcion.Id, respuesta.InscripcionId);
        Assert.Equal(ResultadoDiagnostico.Apto, respuesta.Resultado);
        Assert.NotNull(respuesta.Derivacion);
        Assert.Equal(canal.Id, respuesta.Derivacion!.CanalId);
        Assert.Equal(canal.Nombre, respuesta.Derivacion.CanalNombre);
        Assert.Equal(EstadoDerivacion.EnCola, respuesta.Derivacion.Estado);

        var mia = Assert.Single(await _api.ListarDerivacionesMiasAsync(cliente));
        Assert.Equal(respuesta.Derivacion.Id, mia.Id);
        Assert.Equal(pacienteId, mia.PacienteId);
        Assert.Equal("Juan Pérez", mia.PacienteNombre);
        Assert.Equal(EstadoDerivacion.EnCola, mia.Estado);
        Assert.Equal(mia.FechaDerivacion.AddDays(45), mia.VenceEn);

        var diagnostico = (await _api.ListarInscripcionesDiagnosticoMiasAsync(cliente)).Single();
        Assert.Equal(ResultadoDiagnostico.Apto, diagnostico.Resultado);
        Assert.Equal("Puede participar de la clase de extracción.", diagnostico.ObservacionPaciente);
    }

    [Fact]
    public async Task NoApto_no_deriva_y_no_lleva_canal()
    {
        var facultad = await _api.AdminFacultadAsync();
        var canal = await CanalAsync();
        var (cliente, _, inscripcion) = await AsistioAsync();

        await AssertErrorAsync(await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "NoApto", canal.Id),
            HttpStatusCode.BadRequest, "Con un resultado NoApto no se elige tipo de clase: sacá el canal.");

        var respuesta = await ApiCliente.LeerAsync<ResultadoDiagnosticoResponse>(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "NoApto"));
        Assert.Equal(ResultadoDiagnostico.NoApto, respuesta.Resultado);
        Assert.Null(respuesta.Derivacion);
        Assert.Empty(await _api.ListarDerivacionesMiasAsync(cliente));
        var diagnostico = (await _api.ListarInscripcionesDiagnosticoMiasAsync(cliente)).Single();
        Assert.Equal(ResultadoDiagnostico.NoApto, diagnostico.Resultado);
        Assert.Null(diagnostico.ObservacionPaciente);
    }

    [Fact]
    public async Task Solo_una_inscripcion_Asistio_admite_resultado()
    {
        var facultad = await _api.AdminFacultadAsync();
        var canal = await CanalAsync();
        var (_, _, inscripcion) = await AsistioAsync();
        await ApiCliente.AssertStatusAsync(
            await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, asistio: false), HttpStatusCode.OK);

        await AssertErrorAsync(await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", canal.Id),
            HttpStatusCode.BadRequest, "El resultado se registra solo si el paciente asistió a la clase.");
        await AssertErrorAsync(await _api.RegistrarResultadoDiagnosticoAsync(facultad, 999_999, "NoApto"),
            HttpStatusCode.NotFound, "No existe la inscripción.");
    }

    [Fact]
    public async Task Apto_sin_canal_o_con_un_canal_invalido_falla_con_mensaje_claro()
    {
        var facultad = await _api.AdminFacultadAsync();
        var (_, _, inscripcion) = await AsistioAsync();

        await AssertErrorAsync(await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto"),
            HttpStatusCode.BadRequest, "Para un resultado Apto tenés que elegir el tipo de clase al que lo derivás (canalId).");
        await AssertErrorAsync(await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", 999_999),
            HttpStatusCode.BadRequest, "No existe el tipo de clase 999999.");

        var inactivo = await CanalAsync();
        await ApiCliente.AssertStatusAsync(await _api.DesactivarCanalAsync(facultad, inactivo.Id), HttpStatusCode.OK);
        await AssertErrorAsync(await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", inactivo.Id),
            HttpStatusCode.BadRequest, $"El tipo de clase '{inactivo.Nombre}' no está activo: elegí otro.");

        var animales = await CanalAsync(tipo: TipoPaciente.Animal);
        await AssertErrorAsync(await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", animales.Id),
            HttpStatusCode.BadRequest, $"El tipo de clase '{animales.Nombre}' es para animales: elegí uno para personas.");

        var otraCarrera = await CanalAsync("Medicina Veterinaria", "Semiología");
        await AssertErrorAsync(await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", otraCarrera.Id),
            HttpStatusCode.BadRequest, $"El tipo de clase '{otraCarrera.Nombre}' es de otra carrera: elegí uno de Odontología.");

        await _factory.ConDbAsync(async db =>
            Assert.Null((await db.InscripcionesDiagnostico.SingleAsync(i => i.Id == inscripcion.Id)).Resultado));
    }

    [Fact]
    public async Task La_observacion_tiene_hasta_300_caracteres()
    {
        var facultad = await _api.AdminFacultadAsync();
        var (_, _, inscripcion) = await AsistioAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "NoApto", observacionPaciente: new string('a', 301)),
            HttpStatusCode.BadRequest);
        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "NoApto", observacionPaciente: new string('a', 300)),
            HttpStatusCode.OK);
    }

    [Fact]
    public async Task Solo_la_facultad_registra_resultados_y_ve_la_cola()
    {
        var canal = await CanalAsync();
        var (cliente, _, inscripcion) = await AsistioAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(cliente, inscripcion.Id, "NoApto"), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(await _api.ListarDerivacionesCanalAsync(cliente, canal.Id), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(await _api.GetAsync("/api/derivaciones/mias"), HttpStatusCode.Unauthorized);

        var admin = await _api.AdminAsync();
        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(admin, inscripcion.Id, "NoApto"), HttpStatusCode.OK);
        await AssertErrorAsync(await _api.ListarDerivacionesCanalAsync(admin, 999_999),
            HttpStatusCode.NotFound, "No existe el canal 999999.");
    }

    // --- Corregir el resultado -----------------------------------------------------------

    [Fact]
    public async Task Corregir_a_otro_canal_conserva_el_lugar_y_a_NoApto_cancela_la_derivacion()
    {
        var facultad = await _api.AdminFacultadAsync();
        var extraccion = await CanalAsync();
        var operatoria = await CanalAsync();
        var (cliente, _, inscripcion) = await AsistioAsync();

        var apto = await ApiCliente.LeerAsync<ResultadoDiagnosticoResponse>(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", extraccion.Id));
        var fecha = (await _api.ListarDerivacionesMiasAsync(cliente)).Single().FechaDerivacion;

        var otroCanal = await ApiCliente.LeerAsync<ResultadoDiagnosticoResponse>(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", operatoria.Id));
        Assert.Equal(apto.Derivacion!.Id, otroCanal.Derivacion!.Id);
        Assert.Equal(operatoria.Id, otroCanal.Derivacion.CanalId);
        var mia = (await _api.ListarDerivacionesMiasAsync(cliente)).Single();
        Assert.Equal(fecha, mia.FechaDerivacion);
        Assert.Empty(await ApiCliente.LeerAsync<List<DerivadoCanalResponse>>(await _api.ListarDerivacionesCanalAsync(facultad, extraccion.Id)));

        var noApto = await ApiCliente.LeerAsync<ResultadoDiagnosticoResponse>(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "NoApto"));
        Assert.Null(noApto.Derivacion);
        Assert.Equal(EstadoDerivacion.Cancelada, (await _api.ListarDerivacionesMiasAsync(cliente)).Single().Estado);
        Assert.Empty(await ApiCliente.LeerAsync<List<DerivadoCanalResponse>>(await _api.ListarDerivacionesCanalAsync(facultad, operatoria.Id)));

        // De nuevo Apto: la misma derivacion vuelve a la cola, al final.
        var deNuevo = await ApiCliente.LeerAsync<ResultadoDiagnosticoResponse>(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", operatoria.Id));
        Assert.Equal(apto.Derivacion.Id, deNuevo.Derivacion!.Id);
        Assert.Equal(EstadoDerivacion.EnCola, deNuevo.Derivacion.Estado);
        Assert.True((await _api.ListarDerivacionesMiasAsync(cliente)).Single().FechaDerivacion > fecha);
    }

    [Fact]
    public async Task Con_la_derivacion_asignada_el_resultado_ya_no_se_corrige()
    {
        var facultad = await _api.AdminFacultadAsync();
        var canal = await CanalAsync();
        var (_, _, inscripcion) = await AsistioAsync();
        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", canal.Id), HttpStatusCode.OK);
        await _factory.ConDbAsync(async db =>
        {
            (await db.DerivacionesPaciente.SingleAsync(d => d.InscripcionDiagnosticoId == inscripcion.Id)).Estado = EstadoDerivacion.Asignada;
            await db.SaveChangesAsync();
        });

        await AssertErrorAsync(await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "NoApto"),
            HttpStatusCode.BadRequest, "La derivación ya tiene fecha asignada: el resultado ya no se puede corregir.");
    }

    [Fact]
    public async Task Con_resultado_cargado_la_asistencia_ya_no_cambia()
    {
        var facultad = await _api.AdminFacultadAsync();
        var (_, _, inscripcion) = await AsistioAsync();
        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "NoApto"), HttpStatusCode.OK);

        await AssertErrorAsync(await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, asistio: false),
            HttpStatusCode.BadRequest,
            "Esta inscripción ya tiene el resultado del diagnóstico: la asistencia ya no se puede cambiar.");
        await ApiCliente.AssertStatusAsync(
            await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, asistio: true), HttpStatusCode.OK);
    }

    // --- Colas y listados ----------------------------------------------------------------

    [Fact]
    public async Task La_cola_del_canal_va_por_antiguedad_con_datos_de_contacto()
    {
        var facultad = await _api.AdminFacultadAsync();
        var canal = await CanalAsync();
        var (_, _, primera) = await AsistioAsync("Primera Persona");
        var (_, _, segunda) = await AsistioAsync("Segunda Persona");
        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, primera.Id, "Apto", canal.Id), HttpStatusCode.OK);
        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, segunda.Id, "Apto", canal.Id), HttpStatusCode.OK);

        var cola = await ApiCliente.LeerAsync<List<DerivadoCanalResponse>>(await _api.ListarDerivacionesCanalAsync(facultad, canal.Id));

        Assert.Equal(new[] { "Primera Persona", "Segunda Persona" }, cola.Select(d => d.PacienteNombre));
        Assert.True(cola[0].FechaDerivacion <= cola[1].FechaDerivacion);
    }

    [Fact]
    public async Task Un_cliente_no_ve_derivaciones_ajenas()
    {
        var facultad = await _api.AdminFacultadAsync();
        var canal = await CanalAsync();
        var (_, _, inscripcion) = await AsistioAsync();
        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", canal.Id), HttpStatusCode.OK);

        var otro = await _api.RegistrarClienteAsync();
        Assert.Empty(await _api.ListarDerivacionesMiasAsync(otro));
    }

    // --- Interruptor ExigirDiagnostico ---------------------------------------------------

    [Fact]
    public async Task Con_ExigirDiagnostico_apagado_anotarse_a_la_cola_sigue_igual()
    {
        var canal = await CanalAsync();
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);

        await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, UnaFranja);
    }

    [Fact]
    public async Task Con_ExigirDiagnostico_encendido_hace_falta_una_derivacion_a_ese_canal()
    {
        var facultad = await _api.AdminFacultadAsync();
        var canal = await CanalAsync();
        var otroCanal = await CanalAsync();
        var (cliente, pacienteId, inscripcion) = await AsistioAsync();
        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarResultadoDiagnosticoAsync(facultad, inscripcion.Id, "Apto", canal.Id), HttpStatusCode.OK);
        var sinDiagnostico = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, "Sin Diagnóstico");

        using var exigente = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Diagnostico:ExigirDiagnostico"] = "true"
            })));
        using var http = exigente.CreateClient();

        async Task<HttpResponseMessage> Anotarse(int canalId, int idPaciente)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/canales/{canalId}/cola/paciente")
            {
                Content = System.Net.Http.Json.JsonContent.Create(
                    new Lex.Api.Features.Colas.Entradas.AnotarsePacienteRequest(idPaciente, true, UnaFranja), options: ApiCliente.Json)
            };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", cliente.Token);
            return await http.SendAsync(request);
        }

        await AssertErrorAsync(await Anotarse(canal.Id, sinDiagnostico.Id),
            HttpStatusCode.BadRequest, "Primero tenés que pasar por una clase de diagnóstico.");
        await AssertErrorAsync(await Anotarse(otroCanal.Id, pacienteId),
            HttpStatusCode.BadRequest, "Primero tenés que pasar por una clase de diagnóstico.");
        await ApiCliente.AssertStatusAsync(await Anotarse(canal.Id, pacienteId), HttpStatusCode.Created);
    }
}
