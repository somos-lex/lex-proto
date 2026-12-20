using System.Globalization;
using System.Net;
using Lex.Api.Common;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Diagnosticos;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Tests.Diagnosticos;

// ODO-02, parte 4: confirmar (una sola vez, entre 72 y 24 horas antes), la baja del paciente
// (hasta el inicio, sin sancion), el vencimiento de la confirmacion (NoConfirmo) y la espera
// que sube sola. Todo sin cron: se resuelve al leer u operar. Para llevar una clase a "falta
// poco" se corren sus fechas directo en la base.
[Collection(ApiCollection.Nombre)]
public class ConfirmacionYBajaDiagnosticoTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public ConfirmacionYBajaDiagnosticoTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private async Task<DiagnosticoResponse> ClaseAsync(int cupo = 10, double horasHastaInicio = 240)
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = (await _api.MateriaAsync("Odontología", "Periodoncia")).CarreraId;
        var inicio = DateTime.UtcNow.AddHours(horasHastaInicio);
        return await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(
                carrera, cupo, inicio: inicio, hasta: inicio.AddMinutes(-30))),
            HttpStatusCode.Created);
    }

    private async Task<(Actor Cliente, int PacienteId)> ClienteConPacienteAsync()
    {
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        return (cliente, paciente.Id);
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

    private async Task<InscripcionDiagnostico> InscripcionEnBaseAsync(int id)
    {
        InscripcionDiagnostico i = null!;
        await _factory.ConDbAsync(async db => i = await db.InscripcionesDiagnostico.AsNoTracking().SingleAsync(x => x.Id == id));
        return i;
    }

    private async Task<InscripcionDiagnosticoResponse> MiaAsync(Actor cliente, int id) =>
        (await _api.ListarInscripcionesDiagnosticoMiasAsync(cliente)).Single(i => i.Id == id);

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode esperado, string mensaje)
    {
        var json = await ApiCliente.LeerJsonAsync(response, esperado);
        Assert.Equal(mensaje, json.GetProperty("error").GetString());
    }

    private static string FechaHora(DateTime utc) =>
        HorarioArgentina.AHoraLocal(utc).ToString("d/M HH:mm", CultureInfo.InvariantCulture);

    // --- Confirmar ---------------------------------------------------------------------

    [Fact]
    public async Task Confirma_dentro_de_la_ventana_y_confirmar_de_nuevo_no_falla()
    {
        var clase = await ClaseAsync(horasHastaInicio: 48);
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);
        Assert.Equal(EstadoInscripcionDiagnostico.Inscripta, inscripcion.Estado);

        var confirmada = await ApiCliente.LeerAsync<InscripcionDiagnosticoResponse>(
            await _api.ConfirmarInscripcionDiagnosticoAsync(cliente, inscripcion.Id));
        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, confirmada.Estado);
        var fecha = (await InscripcionEnBaseAsync(inscripcion.Id)).FechaConfirmacion;
        Assert.NotNull(fecha);

        var otraVez = await ApiCliente.LeerAsync<InscripcionDiagnosticoResponse>(
            await _api.ConfirmarInscripcionDiagnosticoAsync(cliente, inscripcion.Id));
        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, otraVez.Estado);
        Assert.Equal(fecha, (await InscripcionEnBaseAsync(inscripcion.Id)).FechaConfirmacion);
    }

    [Fact]
    public async Task Antes_de_la_ventana_no_confirma_y_el_mensaje_dice_cuando()
    {
        var clase = await ClaseAsync(horasHastaInicio: 240);
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);

        await AssertErrorAsync(await _api.ConfirmarInscripcionDiagnosticoAsync(cliente, inscripcion.Id),
            HttpStatusCode.BadRequest,
            $"Podés confirmar entre el {FechaHora(inscripcion.PuedeConfirmarDesde)} y el {FechaHora(inscripcion.PuedeConfirmarHasta)}.");
    }

    [Fact]
    public async Task En_espera_no_se_puede_confirmar()
    {
        var clase = await ClaseAsync(cupo: 1, horasHastaInicio: 48);
        var (c1, p1) = await ClienteConPacienteAsync();
        var (c2, p2) = await ClienteConPacienteAsync();
        await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);
        var espera = await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);

        await AssertErrorAsync(await _api.ConfirmarInscripcionDiagnosticoAsync(c2, espera.Id),
            HttpStatusCode.BadRequest, "Todavía estás en lista de espera: vas a poder confirmar cuando se libere un lugar.");
    }

    [Fact]
    public async Task Una_inscripcion_ajena_o_inexistente_da_404()
    {
        var clase = await ClaseAsync(horasHastaInicio: 48);
        var (duenio, pacienteId) = await ClienteConPacienteAsync();
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(duenio, clase.Id, pacienteId);
        var otro = await _api.RegistrarClienteAsync();

        foreach (var id in new[] { inscripcion.Id, 999_999 })
        {
            await AssertErrorAsync(await _api.ConfirmarInscripcionDiagnosticoAsync(otro, id),
                HttpStatusCode.NotFound, "No existe la inscripción.");
            await AssertErrorAsync(await _api.CancelarInscripcionDiagnosticoAsync(otro, id),
                HttpStatusCode.NotFound, "No existe la inscripción.");
        }
        Assert.Equal(EstadoInscripcionDiagnostico.Inscripta, (await InscripcionEnBaseAsync(inscripcion.Id)).Estado);
    }

    [Fact]
    public async Task Solo_el_cliente_confirma_y_cancela()
    {
        var facultad = await _api.AdminFacultadAsync();
        await ApiCliente.AssertStatusAsync(await _api.ConfirmarInscripcionDiagnosticoAsync(facultad, 1), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(await _api.CancelarInscripcionDiagnosticoAsync(facultad, 1), HttpStatusCode.Forbidden);
    }

    // --- Vencimiento de la confirmacion ----------------------------------------------------

    [Fact]
    public async Task Quien_no_confirma_a_tiempo_pierde_el_lugar_y_la_espera_sube_Confirmada()
    {
        var clase = await ClaseAsync(cupo: 1);
        var (c1, p1) = await ClienteConPacienteAsync();
        var (c2, p2) = await ClienteConPacienteAsync();
        var inscripta = await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);
        var espera = await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);

        // Ya cerro la confirmacion (faltan 12 horas) y nadie consulto todavia.
        await MoverClaseAsync(clase.Id, horasHastaInicio: 12);

        var perdio = await MiaAsync(c1, inscripta.Id);
        Assert.Equal(EstadoInscripcionDiagnostico.Cancelada, perdio.Estado);
        Assert.Equal(MotivoCancelacionInscripcion.NoConfirmo, perdio.MotivoCancelacion);

        var subio = await MiaAsync(c2, espera.Id);
        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, subio.Estado);
        Assert.Null(subio.PosicionEnEspera);
        Assert.NotNull((await InscripcionEnBaseAsync(espera.Id)).FechaPromocion);

        await AssertErrorAsync(await _api.ConfirmarInscripcionDiagnosticoAsync(c1, inscripta.Id),
            HttpStatusCode.BadRequest, "No confirmaste a tiempo: la inscripción se canceló.");
    }

    [Fact]
    public async Task El_vencimiento_tambien_se_resuelve_y_guarda_desde_la_consulta_publica()
    {
        var clase = await ClaseAsync(cupo: 2);
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);
        await MoverClaseAsync(clase.Id, horasHastaInicio: 6);

        var detalle = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.ObtenerDiagnosticoAsync(clase.Id));
        Assert.Equal(2, detalle.CupoLibre);

        var enBase = await InscripcionEnBaseAsync(inscripcion.Id);
        Assert.Equal(EstadoInscripcionDiagnostico.Cancelada, enBase.Estado);
        Assert.Equal(MotivoCancelacionInscripcion.NoConfirmo, enBase.MotivoCancelacion);
    }

    [Fact]
    public async Task Quien_confirmo_a_tiempo_no_pierde_el_lugar_al_vencer_la_ventana()
    {
        var clase = await ClaseAsync(horasHastaInicio: 48);
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);
        await ApiCliente.AssertStatusAsync(await _api.ConfirmarInscripcionDiagnosticoAsync(cliente, inscripcion.Id), HttpStatusCode.OK);

        await MoverClaseAsync(clase.Id, horasHastaInicio: 3);

        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, (await MiaAsync(cliente, inscripcion.Id)).Estado);
    }

    // --- Baja del paciente ---------------------------------------------------------------

    [Fact]
    public async Task Cancelar_libera_el_lugar_y_sube_la_primera_de_la_espera()
    {
        var clase = await ClaseAsync(cupo: 1);
        var (c1, p1) = await ClienteConPacienteAsync();
        var (c2, p2) = await ClienteConPacienteAsync();
        var (c3, p3) = await ClienteConPacienteAsync();
        var inscripta = await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);
        var primera = await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);
        var segunda = await _api.InscribirDiagnosticoOkAsync(c3, clase.Id, p3);

        await ApiCliente.AssertStatusAsync(await _api.CancelarInscripcionDiagnosticoAsync(c1, inscripta.Id), HttpStatusCode.NoContent);

        var cancelada = await MiaAsync(c1, inscripta.Id);
        Assert.Equal(EstadoInscripcionDiagnostico.Cancelada, cancelada.Estado);
        Assert.Equal(MotivoCancelacionInscripcion.PorElPaciente, cancelada.MotivoCancelacion);

        // Faltan 10 dias: sube Inscripta y tiene que confirmar.
        Assert.Equal(EstadoInscripcionDiagnostico.Inscripta, (await MiaAsync(c2, primera.Id)).Estado);
        var sigue = await MiaAsync(c3, segunda.Id);
        Assert.Equal(EstadoInscripcionDiagnostico.EnEspera, sigue.Estado);
        Assert.Equal(1, sigue.PosicionEnEspera);
    }

    [Fact]
    public async Task Cancelar_una_confirmada_con_menos_de_24_horas_sube_la_espera_Confirmada()
    {
        var clase = await ClaseAsync(cupo: 1, horasHastaInicio: 10);
        var (c1, p1) = await ClienteConPacienteAsync();
        var (c2, p2) = await ClienteConPacienteAsync();
        var confirmada = await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);
        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, confirmada.Estado);
        var espera = await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);

        await ApiCliente.AssertStatusAsync(await _api.CancelarInscripcionDiagnosticoAsync(c1, confirmada.Id), HttpStatusCode.NoContent);

        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, (await MiaAsync(c2, espera.Id)).Estado);
    }

    [Fact]
    public async Task Cancelar_estando_en_espera_corre_las_posiciones()
    {
        var clase = await ClaseAsync(cupo: 1);
        var (c1, p1) = await ClienteConPacienteAsync();
        var (c2, p2) = await ClienteConPacienteAsync();
        var (c3, p3) = await ClienteConPacienteAsync();
        await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);
        var primera = await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);
        var segunda = await _api.InscribirDiagnosticoOkAsync(c3, clase.Id, p3);
        Assert.Equal(2, segunda.PosicionEnEspera);

        await ApiCliente.AssertStatusAsync(await _api.CancelarInscripcionDiagnosticoAsync(c2, primera.Id), HttpStatusCode.NoContent);

        Assert.Equal(1, (await MiaAsync(c3, segunda.Id)).PosicionEnEspera);
    }

    [Fact]
    public async Task No_cancela_dos_veces_ni_despues_del_inicio_ni_con_asistencia()
    {
        var (cliente, pacienteId) = await ClienteConPacienteAsync();

        var clase = await ClaseAsync();
        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);
        await ApiCliente.AssertStatusAsync(await _api.CancelarInscripcionDiagnosticoAsync(cliente, inscripcion.Id), HttpStatusCode.NoContent);
        await AssertErrorAsync(await _api.CancelarInscripcionDiagnosticoAsync(cliente, inscripcion.Id),
            HttpStatusCode.BadRequest, "Esta inscripción ya está cancelada.");

        var empezada = await ClaseAsync(horasHastaInicio: 10);
        var confirmada = await _api.InscribirDiagnosticoOkAsync(cliente, empezada.Id, pacienteId);
        await MoverClaseAsync(empezada.Id, horasHastaInicio: -0.5);
        await AssertErrorAsync(await _api.CancelarInscripcionDiagnosticoAsync(cliente, confirmada.Id),
            HttpStatusCode.BadRequest, "La clase ya empezó: no podés cancelar la inscripción.");

        await _factory.ConDbAsync(async db =>
        {
            (await db.InscripcionesDiagnostico.SingleAsync(i => i.Id == confirmada.Id)).Estado = EstadoInscripcionDiagnostico.Ausente;
            await db.SaveChangesAsync();
        });
        await AssertErrorAsync(await _api.CancelarInscripcionDiagnosticoAsync(cliente, confirmada.Id),
            HttpStatusCode.BadRequest, "Esta inscripción ya no se puede cancelar: la asistencia ya está registrada.");
    }

    [Fact]
    public async Task Despues_de_cancelar_se_puede_volver_a_anotar_al_final_de_la_espera()
    {
        var clase = await ClaseAsync(cupo: 1);
        var (c1, p1) = await ClienteConPacienteAsync();
        var (c2, p2) = await ClienteConPacienteAsync();
        var primera = await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);

        await ApiCliente.AssertStatusAsync(await _api.CancelarInscripcionDiagnosticoAsync(c1, primera.Id), HttpStatusCode.NoContent);
        await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);

        var deNuevo = await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);
        Assert.NotEqual(primera.Id, deNuevo.Id);
        Assert.Equal(EstadoInscripcionDiagnostico.EnEspera, deNuevo.Estado);
        Assert.Equal(1, deNuevo.PosicionEnEspera);
        Assert.Equal(2, (await _api.ListarInscripcionesDiagnosticoMiasAsync(c1)).Count);
    }
}
