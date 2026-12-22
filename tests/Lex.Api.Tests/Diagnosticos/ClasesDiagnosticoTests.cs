using System.Net;
using System.Text.Json;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Diagnosticos;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Tests.Diagnosticos;

// ODO-02, parte 2: la facultad publica, edita, cancela y lista clases de diagnostico, y
// cualquiera las ve (solo cantidades). Anotarse por la API llega en la parte 3: las
// inscripciones de estos tests se insertan directo contra la base (ConDbAsync).
[Collection(ApiCollection.Nombre)]
public class ClasesDiagnosticoTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public ClasesDiagnosticoTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private async Task<int> OdontologiaAsync() =>
        (await _api.MateriaAsync("Odontología", "Periodoncia")).CarreraId;

    private async Task<int> CarreraAsync(string nombre)
    {
        var id = 0;
        await _factory.ConDbAsync(async db =>
            id = await db.Carreras.Where(c => c.Nombre == nombre).Select(c => c.CarreraId).FirstAsync());
        return id;
    }

    private async Task<(Actor Cliente, int PacienteId)> ClienteConPacienteAsync(string nombre = "Paciente de Prueba")
    {
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, nombre);
        return (cliente, paciente.Id);
    }

    // Inserta una inscripcion sin pasar por la API (la parte 3 trae el alta real).
    private async Task<int> InsertarInscripcionAsync(
        int claseId, Actor cliente, int pacienteId, EstadoInscripcionDiagnostico estado, DateTime fecha)
    {
        var inscripcion = new InscripcionDiagnostico
        {
            ClaseDiagnosticoId = claseId,
            PacienteId = pacienteId,
            ClienteId = cliente.UsuarioId,
            Estado = estado,
            MotivoCancelacion = estado == EstadoInscripcionDiagnostico.Cancelada
                ? MotivoCancelacionInscripcion.PorElPaciente
                : null,
            FechaInscripcion = fecha
        };
        await _factory.ConDbAsync(async db =>
        {
            db.InscripcionesDiagnostico.Add(inscripcion);
            await db.SaveChangesAsync();
        });
        return inscripcion.Id;
    }

    // Corre la clase al pasado (o al presente) respetando los CHECK de fechas.
    private Task MoverClaseAsync(int claseId, DateTime inicio) =>
        _factory.ConDbAsync(async db =>
        {
            var clase = await db.ClasesDiagnostico.SingleAsync(c => c.Id == claseId);
            clase.InscripcionDesde = inicio.AddDays(-10);
            clase.InscripcionHasta = inicio.AddHours(-2);
            clase.FechaHoraInicio = inicio;
            await db.SaveChangesAsync();
        });

    private async Task<List<InscripcionDiagnostico>> InscripcionesAsync(int claseId)
    {
        List<InscripcionDiagnostico> lista = null!;
        await _factory.ConDbAsync(async db =>
            lista = await db.InscripcionesDiagnostico.AsNoTracking()
                .Where(i => i.ClaseDiagnosticoId == claseId).OrderBy(i => i.Id).ToListAsync());
        return lista;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode esperado, string mensaje)
    {
        var json = await ApiCliente.LeerJsonAsync(response, esperado);
        Assert.Equal(mensaje, json.GetProperty("error").GetString());
    }

    // --- Alta ------------------------------------------------------------------------

    [Fact]
    public async Task AdminFacultad_publica_una_clase()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var inicio = DateTime.UtcNow.AddDays(10);

        var clase = await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(carrera, cupo: 30, inicio: inicio)),
            HttpStatusCode.Created);

        Assert.Equal(carrera, clase.CarreraId);
        Assert.Equal("Odontología", clase.CarreraNombre);
        Assert.Equal("Clase de diagnóstico", clase.Titulo);
        Assert.Equal(inicio, clase.FechaHoraInicio, TimeSpan.FromMilliseconds(1));
        Assert.Equal(DateTimeKind.Utc, clase.FechaHoraInicio.Kind);
        Assert.Equal(120, clase.DuracionMinutos);
        Assert.Equal("Traé tu DNI.", clase.Indicaciones);
        Assert.Equal(30, clase.Cupo);
        Assert.Equal(30, clase.CupoLibre);
        Assert.Equal(0, clase.EnEspera);
        Assert.Equal(EstadoClaseDiagnostico.Publicada, clase.Estado);
        Assert.True(clase.InscripcionAbierta);
    }

    [Fact]
    public async Task Admin_de_LEX_tambien_publica()
    {
        var admin = await _api.AdminAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(admin, await OdontologiaAsync());
        Assert.Equal(EstadoClaseDiagnostico.Publicada, clase.Estado);
    }

    [Fact]
    public async Task Un_cliente_no_puede_publicar_y_sin_token_tampoco()
    {
        var cliente = await _api.RegistrarClienteAsync();
        var body = ApiCliente.ClaseDiagnosticoBody(await OdontologiaAsync());

        await ApiCliente.AssertStatusAsync(await _api.CrearDiagnosticoAsync(cliente, body), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(await _api.PostAsync("/api/diagnosticos", body: body), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Con_la_inscripcion_todavia_sin_abrir_no_figura_abierta()
    {
        var facultad = await _api.AdminFacultadAsync();
        var inicio = DateTime.UtcNow.AddDays(20);
        var clase = await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(
                await OdontologiaAsync(), inicio: inicio, desde: DateTime.UtcNow.AddDays(5))),
            HttpStatusCode.Created);

        Assert.False(clase.InscripcionAbierta);
    }

    [Fact]
    public async Task Rechaza_fechas_incoherentes_y_carrera_inexistente()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var inicio = DateTime.UtcNow.AddDays(10);

        await AssertErrorAsync(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(
                carrera, inicio: DateTime.UtcNow.AddHours(-1), desde: DateTime.UtcNow.AddDays(-3), hasta: DateTime.UtcNow.AddDays(-2))),
            HttpStatusCode.BadRequest, "La clase tiene que empezar en el futuro.");

        await AssertErrorAsync(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(
                carrera, inicio: inicio, desde: inicio.AddDays(-2), hasta: inicio.AddDays(-3))),
            HttpStatusCode.BadRequest, "La inscripción tiene que abrir antes de cerrar.");

        await AssertErrorAsync(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(
                carrera, inicio: inicio, hasta: inicio.AddHours(1))),
            HttpStatusCode.BadRequest, "La inscripción tiene que cerrar antes de que empiece la clase.");

        await AssertErrorAsync(
            await _api.CrearDiagnosticoAsync(facultad, ApiCliente.ClaseDiagnosticoBody(999_999)),
            HttpStatusCode.BadRequest, "La carrera indicada no existe.");
    }

    [Fact]
    public async Task Rechaza_campos_faltantes_o_fuera_de_rango_con_errores_de_validacion()
    {
        var facultad = await _api.AdminFacultadAsync();

        var sinFecha = await _api.CrearDiagnosticoAsync(facultad, new
        {
            carreraId = await OdontologiaAsync(),
            titulo = "Clase",
            duracionMinutos = 120,
            lugar = "Aula 1",
            cupo = 0,
            inscripcionDesde = DateTime.UtcNow,
            inscripcionHasta = DateTime.UtcNow.AddDays(1)
        });

        var json = await ApiCliente.LeerJsonAsync(sinFecha, HttpStatusCode.BadRequest);
        var errores = json.GetProperty("errors");
        Assert.True(errores.TryGetProperty("FechaHoraInicio", out _));
        Assert.True(errores.TryGetProperty("Cupo", out _));
    }

    // --- Lectura -----------------------------------------------------------------------

    [Fact]
    public async Task El_listado_publico_trae_solo_publicadas_y_futuras_y_filtra_por_carrera()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var futura = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        var cancelada = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        await ApiCliente.AssertStatusAsync(await _api.CancelarDiagnosticoAsync(facultad, cancelada.Id), HttpStatusCode.NoContent);
        var pasada = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        await MoverClaseAsync(pasada.Id, DateTime.UtcNow.AddDays(-3));

        var publicas = await ApiCliente.LeerAsync<List<DiagnosticoResponse>>(await _api.ListarDiagnosticosAsync(carrera));
        Assert.Contains(publicas, c => c.Id == futura.Id);
        Assert.DoesNotContain(publicas, c => c.Id == cancelada.Id || c.Id == pasada.Id);
        Assert.All(publicas, c => Assert.Equal(carrera, c.CarreraId));
        Assert.Equal(publicas.OrderBy(c => c.FechaHoraInicio).Select(c => c.Id), publicas.Select(c => c.Id));

        var otraCarrera = await ApiCliente.LeerAsync<List<DiagnosticoResponse>>(
            await _api.ListarDiagnosticosAsync(await CarreraAsync("Medicina")));
        Assert.DoesNotContain(otraCarrera, c => c.Id == futura.Id);
    }

    [Fact]
    public async Task IncluirTodas_trae_pasadas_y_canceladas_solo_a_la_facultad()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var cancelada = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        await ApiCliente.AssertStatusAsync(await _api.CancelarDiagnosticoAsync(facultad, cancelada.Id), HttpStatusCode.NoContent);
        var pasada = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        await MoverClaseAsync(pasada.Id, DateTime.UtcNow.AddDays(-3));

        var todas = await ApiCliente.LeerAsync<List<DiagnosticoResponse>>(
            await _api.ListarDiagnosticosAsync(incluirTodas: true, token: facultad.Token));
        Assert.Contains(todas, c => c.Id == cancelada.Id && c.Estado == EstadoClaseDiagnostico.Cancelada);
        Assert.Contains(todas, c => c.Id == pasada.Id && c.Estado == EstadoClaseDiagnostico.Realizada);

        var cliente = await _api.RegistrarClienteAsync();
        foreach (var token in new[] { cliente.Token, null })
        {
            var ignorado = await ApiCliente.LeerAsync<List<DiagnosticoResponse>>(
                await _api.ListarDiagnosticosAsync(incluirTodas: true, token: token));
            Assert.DoesNotContain(ignorado, c => c.Id == cancelada.Id || c.Id == pasada.Id);
        }
    }

    [Fact]
    public async Task El_detalle_devuelve_cualquier_estado_y_404_con_texto_si_no_existe()
    {
        var facultad = await _api.AdminFacultadAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, await OdontologiaAsync());
        await ApiCliente.AssertStatusAsync(await _api.CancelarDiagnosticoAsync(facultad, clase.Id), HttpStatusCode.NoContent);

        var detalle = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.ObtenerDiagnosticoAsync(clase.Id));
        Assert.Equal(EstadoClaseDiagnostico.Cancelada, detalle.Estado);
        Assert.False(detalle.InscripcionAbierta);

        await AssertErrorAsync(await _api.ObtenerDiagnosticoAsync(999_999), HttpStatusCode.NotFound,
            "No existe la clase de diagnóstico.");
    }

    [Fact]
    public async Task Al_terminar_pasa_a_Realizada_al_consultarla_y_queda_guardado()
    {
        var facultad = await _api.AdminFacultadAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, await OdontologiaAsync());

        // Empezo hace una hora y dura dos: todavia en curso, sigue Publicada.
        await MoverClaseAsync(clase.Id, DateTime.UtcNow.AddHours(-1));
        var enCurso = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.ObtenerDiagnosticoAsync(clase.Id));
        Assert.Equal(EstadoClaseDiagnostico.Publicada, enCurso.Estado);
        Assert.False(enCurso.InscripcionAbierta);

        // Ya termino.
        await MoverClaseAsync(clase.Id, DateTime.UtcNow.AddHours(-3));
        var realizada = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.ObtenerDiagnosticoAsync(clase.Id));
        Assert.Equal(EstadoClaseDiagnostico.Realizada, realizada.Estado);

        await _factory.ConDbAsync(async db =>
            Assert.Equal(EstadoClaseDiagnostico.Realizada,
                (await db.ClasesDiagnostico.AsNoTracking().SingleAsync(c => c.Id == clase.Id)).Estado));
    }

    [Fact]
    public async Task Las_respuestas_publicas_no_traen_datos_de_personas()
    {
        var facultad = await _api.AdminFacultadAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, await OdontologiaAsync(), cupo: 1);
        var (cliente, pacienteId) = await ClienteConPacienteAsync("Juana Privada");
        await InsertarInscripcionAsync(clase.Id, cliente, pacienteId, EstadoInscripcionDiagnostico.Inscripta, DateTime.UtcNow);

        var crudo = await (await _api.ObtenerDiagnosticoAsync(clase.Id)).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Juana Privada", crudo);
        Assert.DoesNotContain("paciente", crudo, StringComparison.OrdinalIgnoreCase);

        var detalle = JsonSerializer.Deserialize<DiagnosticoResponse>(crudo, ApiCliente.Json)!;
        Assert.Equal(0, detalle.CupoLibre);
    }

    // --- Edicion -----------------------------------------------------------------------

    [Fact]
    public async Task Edita_una_clase_y_responde_200_con_la_clase()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, carrera);

        var editada = await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.ActualizarDiagnosticoAsync(facultad, clase.Id,
                ApiCliente.ClaseDiagnosticoBody(carrera, cupo: 25, titulo: "Clase de diagnóstico (turno tarde)")));

        Assert.Equal(clase.Id, editada.Id);
        Assert.Equal(25, editada.Cupo);
        Assert.Equal("Clase de diagnóstico (turno tarde)", editada.Titulo);
    }

    [Fact]
    public async Task No_baja_el_cupo_por_debajo_de_los_ocupados()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, carrera, cupo: 5);
        for (var i = 0; i < 3; i++)
        {
            var (cliente, pacienteId) = await ClienteConPacienteAsync();
            await InsertarInscripcionAsync(clase.Id, cliente, pacienteId,
                i == 0 ? EstadoInscripcionDiagnostico.Confirmada : EstadoInscripcionDiagnostico.Inscripta, DateTime.UtcNow);
        }

        await AssertErrorAsync(
            await _api.ActualizarDiagnosticoAsync(facultad, clase.Id, ApiCliente.ClaseDiagnosticoBody(carrera, cupo: 2)),
            HttpStatusCode.BadRequest, "No podés bajar el cupo a menos de 3, que son los lugares ocupados.");

        var conTres = await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.ActualizarDiagnosticoAsync(facultad, clase.Id, ApiCliente.ClaseDiagnosticoBody(carrera, cupo: 3)));
        Assert.Equal(0, conTres.CupoLibre);
    }

    [Fact]
    public async Task Si_sube_el_cupo_la_espera_sube_por_orden_de_llegada()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, carrera, cupo: 1);
        var t0 = DateTime.UtcNow.AddHours(-5);

        var (c1, p1) = await ClienteConPacienteAsync();
        await InsertarInscripcionAsync(clase.Id, c1, p1, EstadoInscripcionDiagnostico.Inscripta, t0);
        var (c3, p3) = await ClienteConPacienteAsync();
        var tercera = await InsertarInscripcionAsync(clase.Id, c3, p3, EstadoInscripcionDiagnostico.EnEspera, t0.AddHours(2));
        var (c2, p2) = await ClienteConPacienteAsync();
        var segunda = await InsertarInscripcionAsync(clase.Id, c2, p2, EstadoInscripcionDiagnostico.EnEspera, t0.AddHours(1));

        var editada = await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.ActualizarDiagnosticoAsync(facultad, clase.Id, ApiCliente.ClaseDiagnosticoBody(carrera, cupo: 2)));
        Assert.Equal(0, editada.CupoLibre);
        Assert.Equal(1, editada.EnEspera);

        var inscripciones = await InscripcionesAsync(clase.Id);
        var subio = inscripciones.Single(i => i.Id == segunda);
        Assert.Equal(EstadoInscripcionDiagnostico.Inscripta, subio.Estado);
        Assert.NotNull(subio.FechaPromocion);
        Assert.Equal(EstadoInscripcionDiagnostico.EnEspera, inscripciones.Single(i => i.Id == tercera).Estado);
    }

    [Fact]
    public async Task Si_sube_el_cupo_a_menos_de_24_horas_la_espera_entra_Confirmada()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var inicio = DateTime.UtcNow.AddHours(12);
        var body = ApiCliente.ClaseDiagnosticoBody(carrera, cupo: 1, inicio: inicio);
        var clase = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.CrearDiagnosticoAsync(facultad, body), HttpStatusCode.Created);

        var (c1, p1) = await ClienteConPacienteAsync();
        await InsertarInscripcionAsync(clase.Id, c1, p1, EstadoInscripcionDiagnostico.Confirmada, DateTime.UtcNow.AddHours(-3));
        var (c2, p2) = await ClienteConPacienteAsync();
        var espera = await InsertarInscripcionAsync(clase.Id, c2, p2, EstadoInscripcionDiagnostico.EnEspera, DateTime.UtcNow.AddHours(-2));

        await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.ActualizarDiagnosticoAsync(facultad, clase.Id, ApiCliente.ClaseDiagnosticoBody(carrera, cupo: 2, inicio: inicio)));

        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, (await InscripcionesAsync(clase.Id)).Single(i => i.Id == espera).Estado);
    }

    [Fact]
    public async Task No_cambia_la_carrera_si_ya_hay_inscripciones()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var otra = await CarreraAsync("Medicina");
        Assert.NotEqual(carrera, otra);
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        var (cliente, pacienteId) = await ClienteConPacienteAsync();
        await InsertarInscripcionAsync(clase.Id, cliente, pacienteId, EstadoInscripcionDiagnostico.Inscripta, DateTime.UtcNow);

        await AssertErrorAsync(
            await _api.ActualizarDiagnosticoAsync(facultad, clase.Id, ApiCliente.ClaseDiagnosticoBody(otra)),
            HttpStatusCode.BadRequest, "No podés cambiar la carrera de una clase que ya tiene inscripciones.");

        var sinInscripciones = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        var cambiada = await ApiCliente.LeerAsync<DiagnosticoResponse>(
            await _api.ActualizarDiagnosticoAsync(facultad, sinInscripciones.Id, ApiCliente.ClaseDiagnosticoBody(otra)));
        Assert.Equal(otra, cambiada.CarreraId);
    }

    [Fact]
    public async Task No_edita_una_clase_empezada_ni_cancelada_ni_inexistente()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();

        var empezada = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        await MoverClaseAsync(empezada.Id, DateTime.UtcNow.AddMinutes(-10));
        await AssertErrorAsync(
            await _api.ActualizarDiagnosticoAsync(facultad, empezada.Id, ApiCliente.ClaseDiagnosticoBody(carrera)),
            HttpStatusCode.BadRequest, "La clase ya empezó: ya no se puede editar.");

        var cancelada = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        await ApiCliente.AssertStatusAsync(await _api.CancelarDiagnosticoAsync(facultad, cancelada.Id), HttpStatusCode.NoContent);
        await AssertErrorAsync(
            await _api.ActualizarDiagnosticoAsync(facultad, cancelada.Id, ApiCliente.ClaseDiagnosticoBody(carrera)),
            HttpStatusCode.BadRequest, "Esta clase fue cancelada: ya no se puede editar.");

        await AssertErrorAsync(
            await _api.ActualizarDiagnosticoAsync(facultad, 999_999, ApiCliente.ClaseDiagnosticoBody(carrera)),
            HttpStatusCode.NotFound, "No existe la clase de diagnóstico.");
    }

    // --- Cancelar ----------------------------------------------------------------------

    [Fact]
    public async Task Cancelar_la_clase_cancela_las_inscripciones_activas_sin_tocar_el_resto()
    {
        var facultad = await _api.AdminFacultadAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, await OdontologiaAsync(), cupo: 2);
        var ahora = DateTime.UtcNow;
        var (c1, p1) = await ClienteConPacienteAsync();
        var (c2, p2) = await ClienteConPacienteAsync();
        var (c3, p3) = await ClienteConPacienteAsync();
        var (c4, p4) = await ClienteConPacienteAsync();
        var inscripta = await InsertarInscripcionAsync(clase.Id, c1, p1, EstadoInscripcionDiagnostico.Inscripta, ahora);
        var confirmada = await InsertarInscripcionAsync(clase.Id, c2, p2, EstadoInscripcionDiagnostico.Confirmada, ahora);
        var enEspera = await InsertarInscripcionAsync(clase.Id, c3, p3, EstadoInscripcionDiagnostico.EnEspera, ahora);
        var yaCancelada = await InsertarInscripcionAsync(clase.Id, c4, p4, EstadoInscripcionDiagnostico.Cancelada, ahora);

        await ApiCliente.AssertStatusAsync(await _api.CancelarDiagnosticoAsync(facultad, clase.Id), HttpStatusCode.NoContent);

        var inscripciones = await InscripcionesAsync(clase.Id);
        foreach (var id in new[] { inscripta, confirmada, enEspera })
        {
            var i = inscripciones.Single(x => x.Id == id);
            Assert.Equal(EstadoInscripcionDiagnostico.Cancelada, i.Estado);
            Assert.Equal(MotivoCancelacionInscripcion.ClaseCancelada, i.MotivoCancelacion);
        }
        Assert.Equal(MotivoCancelacionInscripcion.PorElPaciente, inscripciones.Single(x => x.Id == yaCancelada).MotivoCancelacion);

        var detalle = await ApiCliente.LeerAsync<DiagnosticoResponse>(await _api.ObtenerDiagnosticoAsync(clase.Id));
        Assert.Equal(EstadoClaseDiagnostico.Cancelada, detalle.Estado);
    }

    [Fact]
    public async Task No_cancela_una_clase_ya_cancelada_realizada_o_empezada()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();

        var clase = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        await ApiCliente.AssertStatusAsync(await _api.CancelarDiagnosticoAsync(facultad, clase.Id), HttpStatusCode.NoContent);
        await AssertErrorAsync(await _api.CancelarDiagnosticoAsync(facultad, clase.Id),
            HttpStatusCode.BadRequest, "Esta clase ya está cancelada.");

        var realizada = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        await MoverClaseAsync(realizada.Id, DateTime.UtcNow.AddDays(-2));
        await AssertErrorAsync(await _api.CancelarDiagnosticoAsync(facultad, realizada.Id),
            HttpStatusCode.BadRequest, "Esta clase ya se realizó: no se puede cancelar.");

        var empezada = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        await MoverClaseAsync(empezada.Id, DateTime.UtcNow.AddMinutes(-10));
        await AssertErrorAsync(await _api.CancelarDiagnosticoAsync(facultad, empezada.Id),
            HttpStatusCode.BadRequest, "La clase ya empezó: no se puede cancelar.");

        await AssertErrorAsync(await _api.CancelarDiagnosticoAsync(facultad, 999_999),
            HttpStatusCode.NotFound, "No existe la clase de diagnóstico.");
    }

    [Fact]
    public async Task Un_cliente_no_edita_ni_cancela()
    {
        var facultad = await _api.AdminFacultadAsync();
        var carrera = await OdontologiaAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, carrera);
        var cliente = await _api.RegistrarClienteAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.ActualizarDiagnosticoAsync(cliente, clase.Id, ApiCliente.ClaseDiagnosticoBody(carrera)), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(await _api.CancelarDiagnosticoAsync(cliente, clase.Id), HttpStatusCode.Forbidden);
    }

    // --- Inscriptos (facultad) ---------------------------------------------------------

    [Fact]
    public async Task La_facultad_ve_los_inscriptos_en_todos_los_estados_con_DNI_y_telefono()
    {
        var facultad = await _api.AdminFacultadAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, await OdontologiaAsync(), cupo: 2);
        var t0 = DateTime.UtcNow.AddHours(-10);

        var (cCancelada, pCancelada) = await ClienteConPacienteAsync("Ana Cancelada");
        var (cEspera, pEspera) = await ClienteConPacienteAsync("Beto Espera");
        var (cConfirmada, pConfirmada) = await ClienteConPacienteAsync("Carla Confirmada");
        var (cInscripta, pInscripta) = await ClienteConPacienteAsync("Dario Inscripto");

        var cancelada = await InsertarInscripcionAsync(clase.Id, cCancelada, pCancelada, EstadoInscripcionDiagnostico.Cancelada, t0);
        var espera = await InsertarInscripcionAsync(clase.Id, cEspera, pEspera, EstadoInscripcionDiagnostico.EnEspera, t0.AddHours(3));
        var inscripta = await InsertarInscripcionAsync(clase.Id, cInscripta, pInscripta, EstadoInscripcionDiagnostico.Inscripta, t0.AddHours(2));
        var confirmada = await InsertarInscripcionAsync(clase.Id, cConfirmada, pConfirmada, EstadoInscripcionDiagnostico.Confirmada, t0.AddHours(1));

        await _factory.ConDbAsync(async db =>
        {
            (await db.Pacientes.SingleAsync(p => p.Id == pConfirmada)).Dni = "30123456";
            (await db.Usuarios.SingleAsync(u => u.UsuarioId == cConfirmada.UsuarioId)).Telefono = "3794000000";
            await db.SaveChangesAsync();
        });

        var inscriptos = await ApiCliente.LeerAsync<List<InscriptoClaseResponse>>(
            await _api.ListarInscriptosDiagnosticoAsync(facultad, clase.Id));

        Assert.Equal(new[] { confirmada, inscripta, espera, cancelada }, inscriptos.Select(i => i.Id));

        var carla = inscriptos[0];
        Assert.Equal(EstadoInscripcionDiagnostico.Confirmada, carla.Estado);
        Assert.Equal("Carla Confirmada", carla.PacienteNombre);
        Assert.Equal("30123456", carla.PacienteDni);
        Assert.Equal("3794000000", carla.TelefonoContacto);

        Assert.Null(inscriptos[1].PacienteDni);
        Assert.Null(inscriptos[1].TelefonoContacto);
        Assert.Equal(EstadoInscripcionDiagnostico.Cancelada, inscriptos[3].Estado);
    }

    [Fact]
    public async Task Solo_la_facultad_ve_los_inscriptos()
    {
        var facultad = await _api.AdminFacultadAsync();
        var clase = await _api.CrearDiagnosticoOkAsync(facultad, await OdontologiaAsync());
        var cliente = await _api.RegistrarClienteAsync();

        await ApiCliente.AssertStatusAsync(await _api.ListarInscriptosDiagnosticoAsync(cliente, clase.Id), HttpStatusCode.Forbidden);
        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync($"/api/diagnosticos/{clase.Id}/inscripciones"), HttpStatusCode.Unauthorized);
        await AssertErrorAsync(await _api.ListarInscriptosDiagnosticoAsync(facultad, 999_999),
            HttpStatusCode.NotFound, "No existe la clase de diagnóstico.");
    }
}
