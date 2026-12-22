using System.Net;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Diagnosticos;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Tests.Diagnosticos;

// ODO-02, parte 5: la facultad marca la asistencia (desde el inicio, sobre confirmadas, y la
// puede corregir) y las ausencias marcadas asi alimentan el bloqueo de la inscripcion.
[Collection(ApiCollection.Nombre)]
public class AsistenciaDiagnosticoTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public AsistenciaDiagnosticoTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private async Task<DiagnosticoResponse> ClaseAsync(int cupo = 10, double horasHastaInicio = 10)
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = (await _api.MateriaAsync("Odontología", "Periodoncia")).CarreraId;
        var inicio = DateTime.UtcNow.AddHours(horasHastaInicio);
        return await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(
                carrera, cupo, inicio: inicio, hasta: inicio.AddMinutes(-30))),
            HttpStatusCode.Created);
    }

    // Corre el inicio de la clase a `horasHastaInicio` desde ahora (negativo = ya empezo).
    private Task MoverClaseAsync(int claseId, double horasHastaInicio) =>
        _factory.ConDbAsync(async db =>
        {
            var c = await db.ClasesDiagnostico.SingleAsync(x => x.Id == claseId);
            var inicio = DateTime.UtcNow.AddHours(horasHastaInicio);
            c.InscripcionDesde = inicio.AddDays(-10);
            c.InscripcionHasta = inicio.AddMinutes(-30);
            c.FechaHoraInicio = inicio;
            await db.SaveChangesAsync();
        });

    // Una clase que empieza en 10 horas (la inscripcion entra Confirmada) y que despues se
    // corre a "empezo hace `horasDesdeInicio`".
    private async Task<(DiagnosticoResponse Clase, InscripcionDiagnosticoResponse Inscripcion)> ConfirmadaEnClaseEmpezadaAsync(
        Actor cliente, int pacienteId, double horasDesdeInicio = 0.5)
    {
        var clase = await ClaseAsync();
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);
        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, inscripcion.Estado);
        await MoverClaseAsync(clase.Id, -horasDesdeInicio);
        return (clase, inscripcion);
    }

    private async Task<(Actor Cliente, int PacienteId)> ClienteConPacienteAsync()
    {
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        return (cliente, paciente.Id);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode esperado, string mensaje)
    {
        var json = await ApiCliente.LeerJsonAsync(response, esperado);
        Assert.Equal(mensaje, json.GetProperty("error").GetString());
    }

    [Fact]
    public async Task La_facultad_marca_asistio_o_ausente_y_lo_puede_corregir()
    {
        var facultad = await _api.AdminFacultadAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var (clase, inscripcion) = await ConfirmadaEnClaseEmpezadaAsync(cliente, pacienteId);

        var ausente = await ApiCliente.LeerAsync<AsistenciaDiagnosticoResponse>(
            await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, asistio: false));
        Assert.Equal(inscripcion.Id, ausente.Id);
        Assert.Equal(EstadoInscripcionDiagnostico.Ausente, ausente.Estado);

        var asistio = await ApiCliente.LeerAsync<AsistenciaDiagnosticoResponse>(
            await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, asistio: true));
        Assert.Equal(EstadoInscripcionDiagnostico.Asistio, asistio.Estado);

        var otraVez = await ApiCliente.LeerAsync<AsistenciaDiagnosticoResponse>(
            await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, asistio: true));
        Assert.Equal(EstadoInscripcionDiagnostico.Asistio, otraVez.Estado);

        var inscriptos = await ApiCliente.LeerAsync<List<InscriptoClaseResponse>>(
            await _api.ListarInscriptosDiagnosticoAsync(facultad, clase.Id));
        Assert.Equal(EstadoInscripcionDiagnostico.Asistio, inscriptos.Single().Estado);
        var mia = (await _api.ListarInscripcionesDiagnosticoMiasAsync(cliente)).Single();
        Assert.Equal(EstadoInscripcionDiagnostico.Asistio, mia.Estado);
    }

    [Fact]
    public async Task Tambien_se_marca_y_corrige_despues_de_que_la_clase_termino()
    {
        var facultad = await _api.AdminFacultadAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var (clase, inscripcion) = await ConfirmadaEnClaseEmpezadaAsync(cliente, pacienteId, horasDesdeInicio: 72);

        await ApiCliente.AssertStatusAsync(await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, true), HttpStatusCode.OK);
        await ApiCliente.AssertStatusAsync(await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, false), HttpStatusCode.OK);

        var detalle = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.ObtenerDiagnosticoAsync(clase.Id));
        Assert.Equal(EstadoClaseDiagnostico.Realizada, detalle.Estado);
    }

    [Fact]
    public async Task Antes_del_inicio_no_se_marca()
    {
        var facultad = await _api.AdminFacultadAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var clase = await ClaseAsync();
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);

        var json = await ApiCliente.LeerJsonAsync(
            await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, true), HttpStatusCode.BadRequest);
        Assert.StartsWith("La asistencia se marca desde que empieza la clase, el ", json.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Solo_se_marca_sobre_confirmadas()
    {
        var facultad = await _api.AdminFacultadAsync();
        var clase = await ClaseAsync(cupo: 1);
        var (c1, p1) = await ClienteConPacienteAsync();
        var (c2, p2) = await ClienteConPacienteAsync();
        var (c3, p3) = await ClienteConPacienteAsync();
        await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);
        var espera = await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);
        var cancelada = await _api.InscribirDiagnosticoOkAsync(c3, clase.Id, p3);
        await ApiCliente.AssertStatusAsync(await _api.CancelarInscripcionDiagnosticoAsync(c3, cancelada.Id), HttpStatusCode.NoContent);
        await MoverClaseAsync(clase.Id, -0.5);

        foreach (var id in new[] { espera.Id, cancelada.Id })
            await AssertErrorAsync(await _api.MarcarAsistenciaDiagnosticoAsync(facultad, id, true),
                HttpStatusCode.BadRequest, "Solo se marca la asistencia de inscripciones confirmadas.");
    }

    [Fact]
    public async Task En_una_clase_cancelada_no_se_marca()
    {
        var facultad = await _api.AdminFacultadAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var clase = await ClaseAsync();
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);
        await ApiCliente.AssertStatusAsync(await _api.CancelarDiagnosticoAsync(facultad, clase.Id), HttpStatusCode.NoContent);
        await MoverClaseAsync(clase.Id, -0.5);

        await AssertErrorAsync(await _api.MarcarAsistenciaDiagnosticoAsync(facultad, inscripcion.Id, false),
            HttpStatusCode.BadRequest, "Esta clase fue cancelada.");
    }

    [Fact]
    public async Task Inexistente_da_404_y_solo_la_facultad_marca()
    {
        var facultad = await _api.AdminFacultadAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var (_, inscripcion) = await ConfirmadaEnClaseEmpezadaAsync(cliente, pacienteId);

        await AssertErrorAsync(await _api.MarcarAsistenciaDiagnosticoAsync(facultad, 999_999, true),
            HttpStatusCode.NotFound, "No existe la inscripción.");
        await ApiCliente.AssertStatusAsync(await _api.MarcarAsistenciaDiagnosticoAsync(cliente, inscripcion.Id, true), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync($"/api/inscripciones-diagnostico/{inscripcion.Id}/asistencia", body: new { asistio = true }),
            HttpStatusCode.Unauthorized);
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync($"/api/inscripciones-diagnostico/{inscripcion.Id}/asistencia", facultad.Token, new { }),
            HttpStatusCode.BadRequest);

        var admin = await _api.AdminAsync();
        await ApiCliente.AssertStatusAsync(await _api.MarcarAsistenciaDiagnosticoAsync(admin, inscripcion.Id, true), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Dos_ausencias_marcadas_bloquean_y_corregir_una_desbloquea()
    {
        var facultad = await _api.AdminFacultadAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();

        var (_, primera) = await ConfirmadaEnClaseEmpezadaAsync(cliente, pacienteId, horasDesdeInicio: 48);
        await ApiCliente.AssertStatusAsync(await _api.MarcarAsistenciaDiagnosticoAsync(facultad, primera.Id, false), HttpStatusCode.OK);
        var (_, segunda) = await ConfirmadaEnClaseEmpezadaAsync(cliente, pacienteId, horasDesdeInicio: 3);
        await ApiCliente.AssertStatusAsync(await _api.MarcarAsistenciaDiagnosticoAsync(facultad, segunda.Id, false), HttpStatusCode.OK);

        var nueva = await ClaseAsync(horasHastaInicio: 240);
        var json = await ApiCliente.LeerJsonAsync(
            await _api.InscribirDiagnosticoAsync(cliente, nueva.Id, pacienteId), HttpStatusCode.BadRequest);
        Assert.Contains("porque faltó a 2 clases de diagnóstico.", json.GetProperty("error").GetString());

        // La facultad se habia equivocado: el paciente si vino a la segunda.
        await ApiCliente.AssertStatusAsync(await _api.MarcarAsistenciaDiagnosticoAsync(facultad, segunda.Id, true), HttpStatusCode.OK);
        await _api.InscribirDiagnosticoOkAsync(cliente, nueva.Id, pacienteId);
    }
}
