using System.Net;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Diagnosticos;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Tests.Diagnosticos;

// ODO-02, parte 3: el cliente anota a sus pacientes (cupo, lista de espera, bloqueo por
// ausencias) y ve sus inscripciones. Las ausencias, que marca la facultad en la parte 5, se
// insertan directo contra la base.
[Collection(ApiCollection.Nombre)]
public class InscripcionesDiagnosticoTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public InscripcionesDiagnosticoTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private async Task<int> OdontologiaAsync() =>
        (await _api.MateriaAsync("Odontología", "Periodoncia")).CarreraId;

    private async Task<DiagnosticoResponse> ClaseAsync(int cupo = 10, DateTime? inicio = null, DateTime? desde = null)
    {
        var facultad = await _api.AdminFacultadAsync();
        return await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(
                await OdontologiaAsync(), cupo, inicio: inicio ?? DateTime.UtcNow.AddDays(10), desde: desde)),
            HttpStatusCode.Created);
    }

    private async Task<(Actor Cliente, int PacienteId)> ClienteConPacienteAsync(
        TipoPaciente tipo = TipoPaciente.Humano, string nombre = "Paciente de Prueba")
    {
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, tipo, nombre);
        return (cliente, paciente.Id);
    }

    // Una clase ya dada (hace `diasAtras` dias) donde el paciente figura Ausente.
    private async Task AusenciaAsync(Actor cliente, int pacienteId, double diasAtras)
    {
        var clase = await ClaseAsync();
        var inicio = DateTime.UtcNow.AddDays(-diasAtras);
        await _factory.ConDbAsync(async db =>
        {
            var c = await db.ClasesDiagnostico.SingleAsync(x => x.Id == clase.Id);
            c.InscripcionDesde = inicio.AddDays(-10);
            c.InscripcionHasta = inicio.AddHours(-2);
            c.FechaHoraInicio = inicio;
            c.Estado = EstadoClaseDiagnostico.Realizada;
            db.InscripcionesDiagnostico.Add(new InscripcionDiagnostico
            {
                ClaseDiagnosticoId = clase.Id,
                PacienteId = pacienteId,
                ClienteId = cliente.UsuarioId,
                Estado = EstadoInscripcionDiagnostico.Ausente,
                FechaInscripcion = inicio.AddDays(-5)
            });
            await db.SaveChangesAsync();
        });
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode esperado, string mensaje)
    {
        var json = await ApiCliente.LeerJsonAsync(response, esperado);
        Assert.Equal(mensaje, json.GetProperty("error").GetString());
    }

    // --- Anotarse ----------------------------------------------------------------------

    [Fact]
    public async Task Con_lugar_queda_Inscripta_con_la_ventana_de_confirmacion()
    {
        var clase = await ClaseAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync(nombre: "Juan Pérez");

        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);

        Assert.Equal(EstadoInscripcionDiagnostico.Inscripta, inscripcion.Estado);
        Assert.Equal(clase.Id, inscripcion.ClaseId);
        Assert.Equal(clase.Titulo, inscripcion.ClaseTitulo);
        Assert.Equal(clase.FechaHoraInicio, inscripcion.FechaHoraInicio);
        Assert.Equal(clase.Lugar, inscripcion.Lugar);
        Assert.Equal(pacienteId, inscripcion.PacienteId);
        Assert.Equal("Juan Pérez", inscripcion.PacienteNombre);
        Assert.Equal(clase.FechaHoraInicio.AddHours(-72), inscripcion.PuedeConfirmarDesde);
        Assert.Equal(clase.FechaHoraInicio.AddHours(-24), inscripcion.PuedeConfirmarHasta);
        Assert.Null(inscripcion.PosicionEnEspera);
        Assert.Null(inscripcion.MotivoCancelacion);

        var detalle = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.ObtenerDiagnosticoAsync(clase.Id));
        Assert.Equal(9, detalle.CupoLibre);
    }

    [Fact]
    public async Task Sin_lugar_queda_en_espera_con_su_posicion()
    {
        var clase = await ClaseAsync(cupo: 1);
        var (c1, p1) = await ClienteConPacienteAsync();
        var (c2, p2) = await ClienteConPacienteAsync();
        var (c3, p3) = await ClienteConPacienteAsync();

        var primera = await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);
        var segunda = await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);
        var tercera = await _api.InscribirDiagnosticoOkAsync(c3, clase.Id, p3);

        Assert.Equal(EstadoInscripcionDiagnostico.Inscripta, primera.Estado);
        Assert.Equal(EstadoInscripcionDiagnostico.EnEspera, segunda.Estado);
        Assert.Equal(1, segunda.PosicionEnEspera);
        Assert.Equal(EstadoInscripcionDiagnostico.EnEspera, tercera.Estado);
        Assert.Equal(2, tercera.PosicionEnEspera);

        var detalle = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.ObtenerDiagnosticoAsync(clase.Id));
        Assert.Equal(0, detalle.CupoLibre);
        Assert.Equal(2, detalle.EnEspera);
    }

    [Fact]
    public async Task Con_menos_de_24_horas_y_lugar_entra_Confirmada()
    {
        var clase = await ClaseAsync(inicio: DateTime.UtcNow.AddHours(12));
        var (cliente, pacienteId) = await ClienteConPacienteAsync();

        var inscripcion = await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);

        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, inscripcion.Estado);
    }

    [Fact]
    public async Task Dos_a_la_vez_por_el_ultimo_lugar_una_entra_y_el_resto_queda_en_espera()
    {
        var clase = await ClaseAsync(cupo: 1);
        var participantes = new List<(Actor Cliente, int PacienteId)>();
        for (var i = 0; i < 5; i++)
            participantes.Add(await ClienteConPacienteAsync());

        var respuestas = await Task.WhenAll(participantes.Select(p =>
            _api.InscribirDiagnosticoAsync(p.Cliente, clase.Id, p.PacienteId)));

        var inscripciones = new List<InscripcionDiagnosticoResponse>();
        foreach (var r in respuestas)
            inscripciones.Add(await ApiCliente.LeerAsync<InscripcionDiagnosticoResponse>(r, HttpStatusCode.Created));

        Assert.Single(inscripciones, i => i.Estado == EstadoInscripcionDiagnostico.Inscripta);
        var espera = inscripciones.Where(i => i.Estado == EstadoInscripcionDiagnostico.EnEspera).ToList();
        Assert.Equal(4, espera.Count);
        Assert.Equal(new int?[] { 1, 2, 3, 4 }, espera.Select(i => i.PosicionEnEspera).OrderBy(p => p));

        var detalle = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.ObtenerDiagnosticoAsync(clase.Id));
        Assert.Equal(0, detalle.CupoLibre);
        Assert.Equal(4, detalle.EnEspera);
    }

    [Fact]
    public async Task Un_paciente_animal_no_se_puede_anotar()
    {
        var clase = await ClaseAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync(TipoPaciente.Animal);

        await AssertErrorAsync(await _api.InscribirDiagnosticoAsync(cliente, clase.Id, pacienteId),
            HttpStatusCode.BadRequest, "Las clases de diagnóstico de Odontología son solo para personas.");
    }

    [Fact]
    public async Task Un_paciente_ajeno_o_una_clase_inexistente_dan_404()
    {
        var clase = await ClaseAsync();
        var (_, pacienteAjeno) = await ClienteConPacienteAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();

        await AssertErrorAsync(await _api.InscribirDiagnosticoAsync(cliente, clase.Id, pacienteAjeno),
            HttpStatusCode.NotFound, $"No existe el paciente {pacienteAjeno}.");
        await AssertErrorAsync(await _api.InscribirDiagnosticoAsync(cliente, 999_999, pacienteId),
            HttpStatusCode.NotFound, "No existe la clase de diagnóstico.");
    }

    [Fact]
    public async Task Solo_un_cliente_puede_anotar()
    {
        var clase = await ClaseAsync();
        var facultad = await _api.AdminFacultadAsync();

        await ApiCliente.AssertStatusAsync(await _api.InscribirDiagnosticoAsync(facultad, clase.Id, 1), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync($"/api/diagnosticos/{clase.Id}/inscripciones", body: new { pacienteId = 1 }),
            HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Un_paciente_tiene_una_sola_inscripcion_activa()
    {
        var clase = await ClaseAsync();
        var otra = await ClaseAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);

        await AssertErrorAsync(await _api.InscribirDiagnosticoAsync(cliente, otra.Id, pacienteId),
            HttpStatusCode.BadRequest, "Este paciente ya está anotado en otra clase de diagnóstico.");
        await AssertErrorAsync(await _api.InscribirDiagnosticoAsync(cliente, clase.Id, pacienteId),
            HttpStatusCode.BadRequest, "Este paciente ya está anotado en otra clase de diagnóstico.");
    }

    [Fact]
    public async Task No_se_anota_en_una_clase_cancelada_empezada_o_fuera_de_la_inscripcion()
    {
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        var facultad = await _api.AdminFacultadAsync();

        var cancelada = await ClaseAsync();
        await ApiCliente.AssertStatusAsync(await _api.CancelarDiagnosticoAsync(facultad, cancelada.Id), HttpStatusCode.NoContent);
        await AssertErrorAsync(await _api.InscribirDiagnosticoAsync(cliente, cancelada.Id, pacienteId),
            HttpStatusCode.BadRequest, "Esta clase fue cancelada.");

        var empezada = await ClaseAsync();
        await _factory.ConDbAsync(async db =>
        {
            var c = await db.ClasesDiagnostico.SingleAsync(x => x.Id == empezada.Id);
            var inicio = DateTime.UtcNow.AddMinutes(-10);
            c.InscripcionDesde = inicio.AddDays(-5);
            c.InscripcionHasta = inicio;
            c.FechaHoraInicio = inicio;
            await db.SaveChangesAsync();
        });
        await AssertErrorAsync(await _api.InscribirDiagnosticoAsync(cliente, empezada.Id, pacienteId),
            HttpStatusCode.BadRequest, "La clase ya empezó: no se puede anotar a nadie.");

        // Abre el 1/3 a las 9:00 y cierra el 10/3 a las 18:00, hora de Argentina (UTC-3).
        var anio = DateTime.UtcNow.Year + 1;
        var desde = new DateTime(anio, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        var hasta = new DateTime(anio, 3, 10, 21, 0, 0, DateTimeKind.Utc);
        var futura = await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(
                await OdontologiaAsync(), inicio: hasta.AddDays(2), desde: desde, hasta: hasta)),
            HttpStatusCode.Created);
        Assert.False(futura.InscripcionAbierta);
        await AssertErrorAsync(await _api.InscribirDiagnosticoAsync(cliente, futura.Id, pacienteId),
            HttpStatusCode.BadRequest, "La inscripción a esta clase abre el 1/3 09:00 y cierra el 10/3 18:00.");
    }

    // --- Bloqueo por ausencias -----------------------------------------------------------

    [Fact]
    public async Task Dos_ausencias_en_90_dias_bloquean_14_dias_desde_la_ultima()
    {
        var clase = await ClaseAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        await AusenciaAsync(cliente, pacienteId, diasAtras: 40);
        await AusenciaAsync(cliente, pacienteId, diasAtras: 3);

        var hasta = DateTime.UtcNow.AddDays(-3).AddDays(14);
        var fecha = Lex.Api.Common.HorarioArgentina.AHoraLocal(hasta).ToString("d/M", System.Globalization.CultureInfo.InvariantCulture);

        await AssertErrorAsync(await _api.InscribirDiagnosticoAsync(cliente, clase.Id, pacienteId),
            HttpStatusCode.BadRequest, $"No podés anotar a este paciente hasta el {fecha} porque faltó a 2 clases de diagnóstico.");
    }

    [Fact]
    public async Task Una_ausencia_sola_no_bloquea()
    {
        var clase = await ClaseAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        await AusenciaAsync(cliente, pacienteId, diasAtras: 3);

        await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, pacienteId);
    }

    [Fact]
    public async Task Las_ausencias_viejas_o_un_bloqueo_vencido_no_bloquean()
    {
        var clase = await ClaseAsync();

        // Una de las dos fuera de los 90 dias.
        var (c1, p1) = await ClienteConPacienteAsync();
        await AusenciaAsync(c1, p1, diasAtras: 120);
        await AusenciaAsync(c1, p1, diasAtras: 3);
        await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);

        // Las dos dentro de los 90 dias, pero la ultima hace mas de 14: el bloqueo ya paso.
        var (c2, p2) = await ClienteConPacienteAsync();
        await AusenciaAsync(c2, p2, diasAtras: 50);
        await AusenciaAsync(c2, p2, diasAtras: 20);
        await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);
    }

    [Fact]
    public async Task El_bloqueo_es_por_paciente_y_no_por_cliente()
    {
        var clase = await ClaseAsync();
        var cliente = await _api.RegistrarClienteAsync();
        var faltador = (await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, "Faltador")).Id;
        var otro = (await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, "Otro")).Id;
        await AusenciaAsync(cliente, faltador, diasAtras: 30);
        await AusenciaAsync(cliente, faltador, diasAtras: 2);

        await ApiCliente.AssertStatusAsync(await _api.InscribirDiagnosticoAsync(cliente, clase.Id, faltador), HttpStatusCode.BadRequest);
        await _api.InscribirDiagnosticoOkAsync(cliente, clase.Id, otro);
    }

    // --- Mis inscripciones ---------------------------------------------------------------

    [Fact]
    public async Task Mias_trae_todas_las_propias_proximas_primero_y_despues_las_pasadas()
    {
        var cliente = await _api.RegistrarClienteAsync();
        var pacientes = new List<int>();
        for (var i = 0; i < 4; i++)
            pacientes.Add((await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, $"Paciente {i}")).Id);

        var lejana = await ClaseAsync(inicio: DateTime.UtcNow.AddDays(20));
        var cercana = await ClaseAsync(inicio: DateTime.UtcNow.AddDays(5));
        var iLejana = await _api.InscribirDiagnosticoOkAsync(cliente, lejana.Id, pacientes[0]);
        var iCercana = await _api.InscribirDiagnosticoOkAsync(cliente, cercana.Id, pacientes[1]);
        await AusenciaAsync(cliente, pacientes[2], diasAtras: 30);
        await AusenciaAsync(cliente, pacientes[3], diasAtras: 5);

        // Una inscripcion de otro cliente no aparece.
        var (otroCliente, otroPaciente) = await ClienteConPacienteAsync();
        await _api.InscribirDiagnosticoOkAsync(otroCliente, cercana.Id, otroPaciente);

        var mias = await _api.ListarInscripcionesDiagnosticoMiasAsync(cliente);

        Assert.Equal(4, mias.Count);
        Assert.Equal(iCercana.Id, mias[0].Id);
        Assert.Equal(iLejana.Id, mias[1].Id);
        Assert.Equal(pacientes[3], mias[2].PacienteId);
        Assert.Equal(pacientes[2], mias[3].PacienteId);
        Assert.Equal(EstadoInscripcionDiagnostico.Ausente, mias[2].Estado);
        Assert.DoesNotContain(mias, i => i.PacienteId == otroPaciente);
    }

    [Fact]
    public async Task La_facultad_ve_a_los_anotados_por_la_API_en_orden()
    {
        var facultad = await _api.AdminFacultadAsync();
        var clase = await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(await OdontologiaAsync(), cupo: 1)),
            HttpStatusCode.Created);
        var (c1, p1) = await ClienteConPacienteAsync(nombre: "Primera");
        var (c2, p2) = await ClienteConPacienteAsync(nombre: "Segunda");
        await _api.InscribirDiagnosticoOkAsync(c1, clase.Id, p1);
        await _api.InscribirDiagnosticoOkAsync(c2, clase.Id, p2);

        var inscriptos = await ApiCliente.LeerAsync<List<InscriptoClaseResponse>>(
            await _api.ListarInscriptosDiagnosticoAsync(facultad, clase.Id));

        Assert.Equal(new[] { "Primera", "Segunda" }, inscriptos.Select(i => i.PacienteNombre));
        Assert.Equal(new[] { EstadoInscripcionDiagnostico.Inscripta, EstadoInscripcionDiagnostico.EnEspera },
            inscriptos.Select(i => i.Estado));
    }
}
