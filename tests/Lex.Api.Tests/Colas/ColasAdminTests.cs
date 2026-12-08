using System.Net;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas;
using Lex.Api.Features.Colas.Admin;
using Lex.Api.Features.Colas.Canales;
using Lex.Api.Features.Colas.Emparejamientos;
using Lex.Api.Features.Colas.Entradas;
using Lex.Api.Features.Colas.Sanciones;
using Lex.Api.Features.Pacientes;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Lex.Api.Tests.Colas;

// Ticket 08: endpoints de admin (plantones, levantar suspension, por-avisar) y gancho
// interno de procesamiento (POST /api/internal/colas/procesar) protegido por secreto.
[Collection(ApiCollection.Nombre)]
public class ColasAdminTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public ColasAdminTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private async Task<(int MateriaId, int CarreraId)> MateriaPeriodonciaAsync()
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        return (materia.Id, materia.CarreraId);
    }

    private async Task<CanalResponse> CrearCanalAsync(int materiaId, int duracionMinutos = 60)
    {
        var admin = await _api.AdminAsync();
        return await _api.CrearCanalOkAsync(admin, materiaId, $"Canal {Guid.NewGuid():N}", TipoPaciente.Humano, duracionMinutos);
    }

    private static List<FranjaRequest> FranjasTodaLaSemana() =>
        Enum.GetValues<DiaSemana>()
            .Select(d => new FranjaRequest(d, new TimeOnly(0, 0), new TimeOnly(23, 30)))
            .ToList();

    private async Task<(Actor Estudiante, Actor Cliente, PacienteResponse Paciente, EmparejamientoResponse Propuesta)>
        CrearPropuestaAsync(int canalId, int carreraId)
    {
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        await _api.AnotarseEstudianteOkAsync(estudiante, canalId, "Clínica de la Facultad, box 3", FranjasTodaLaSemana());

        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        await _api.AnotarsePacienteOkAsync(cliente, canalId, paciente.Id, FranjasTodaLaSemana());

        var mias = await _api.ListarEmparejamientosMiosAsync(estudiante);
        var propuesta = Assert.Single(mias);
        return (estudiante, cliente, paciente, propuesta);
    }

    private static HttpRequestMessage CrearRequestProcesar(string? secreto = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/internal/colas/procesar");
        if (secreto is not null)
            request.Headers.Add(ColasInternalController.HeaderSecreto, secreto);
        return request;
    }

    // --- Acceso solo Admin ---------------------------------------------------------

    [Fact]
    public async Task Acceso_solo_admin_para_endpoints_admin_colas()
    {
        var (_, carreraId) = await MateriaPeriodonciaAsync();
        var cliente = await _api.RegistrarClienteAsync();
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var admin = await _api.AdminAsync();

        // Sin token -> 401
        await ApiCliente.AssertStatusAsync(await _api.GetAsync("/api/admin/colas/plantones"), HttpStatusCode.Unauthorized);
        await ApiCliente.AssertStatusAsync(await _api.GetAsync("/api/admin/colas/suspensiones"), HttpStatusCode.Unauthorized);
        await ApiCliente.AssertStatusAsync(await _api.PostAsync("/api/admin/suspensiones/1/levantar"), HttpStatusCode.Unauthorized);
        await ApiCliente.AssertStatusAsync(await _api.GetAsync("/api/admin/colas/por-avisar"), HttpStatusCode.Unauthorized);

        // Cliente y Estudiante -> 403
        foreach (var noAdmin in new[] { cliente, estudiante })
        {
            await ApiCliente.AssertStatusAsync(
                await _api.GetAsync("/api/admin/colas/plantones", noAdmin.Token), HttpStatusCode.Forbidden);
            await ApiCliente.AssertStatusAsync(
                await _api.GetAsync("/api/admin/colas/suspensiones", noAdmin.Token), HttpStatusCode.Forbidden);
            await ApiCliente.AssertStatusAsync(
                await _api.PostAsync("/api/admin/suspensiones/1/levantar", noAdmin.Token, new { }), HttpStatusCode.Forbidden);
            await ApiCliente.AssertStatusAsync(
                await _api.GetAsync("/api/admin/colas/por-avisar", noAdmin.Token), HttpStatusCode.Forbidden);
        }

        // Admin -> 200 en los listados
        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync("/api/admin/colas/plantones", admin.Token), HttpStatusCode.OK);
        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync("/api/admin/colas/suspensiones", admin.Token), HttpStatusCode.OK);
        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync("/api/admin/colas/por-avisar", admin.Token), HttpStatusCode.OK);
    }

    // --- Plantones -----------------------------------------------------------------

    [Fact]
    public async Task Listar_plantones_pagina_y_filtra_por_canal_y_usuario()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canalA = await CrearCanalAsync(materiaId);
        var canalB = await CrearCanalAsync(materiaId);

        var (estA, cliA, _, propA) = await CrearPropuestaAsync(canalA.Id, carreraId);
        var (estB, _, _, propB) = await CrearPropuestaAsync(canalB.Id, carreraId);

        var t0 = new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);
        await _factory.ConDbAsync(async db =>
        {
            db.Plantones.AddRange(
                new Planton
                {
                    UsuarioId = estA.UsuarioId,
                    CanalId = canalA.Id,
                    Motivo = MotivoPlanton.NoAceptoPropuesta,
                    EmparejamientoId = propA.Id,
                    Fecha = t0.AddHours(1)
                },
                new Planton
                {
                    UsuarioId = cliA.UsuarioId,
                    CanalId = canalA.Id,
                    Motivo = MotivoPlanton.NoReconfirmo,
                    EmparejamientoId = propA.Id,
                    Fecha = t0.AddHours(2)
                },
                new Planton
                {
                    UsuarioId = estA.UsuarioId,
                    CanalId = canalA.Id,
                    Motivo = MotivoPlanton.CancelacionTardia,
                    EmparejamientoId = propA.Id,
                    Fecha = t0.AddHours(3)
                },
                new Planton
                {
                    UsuarioId = estB.UsuarioId,
                    CanalId = canalB.Id,
                    Motivo = MotivoPlanton.NoAsistio,
                    EmparejamientoId = propB.Id,
                    Fecha = t0.AddHours(4)
                });
            await db.SaveChangesAsync();
        });

        var admin = await _api.AdminAsync();

        // Filtro por canalA (3 registros) con paginacion tamano=2
        var pag1 = await ApiCliente.LeerAsync<PlantonesPaginadosResponse>(
            await _api.GetAsync($"/api/admin/colas/plantones?canalId={canalA.Id}&pagina=1&tamano=2", admin.Token));
        Assert.Equal(3, pag1.Total);
        Assert.Equal(1, pag1.Pagina);
        Assert.Equal(2, pag1.Tamano);
        Assert.Equal(2, pag1.Items.Count);
        Assert.Equal(MotivoPlanton.CancelacionTardia, pag1.Items[0].Motivo);
        Assert.Equal(canalA.Nombre, pag1.Items[0].CanalNombre);
        Assert.False(string.IsNullOrWhiteSpace(pag1.Items[0].UsuarioEmail));

        var pag2 = await ApiCliente.LeerAsync<PlantonesPaginadosResponse>(
            await _api.GetAsync($"/api/admin/colas/plantones?canalId={canalA.Id}&pagina=2&tamano=2", admin.Token));
        Assert.Equal(3, pag2.Total);
        var ultimo = Assert.Single(pag2.Items);
        Assert.Equal(MotivoPlanton.NoAceptoPropuesta, ultimo.Motivo);
        Assert.Equal(estA.UsuarioId, ultimo.UsuarioId);

        // Filtro por usuario (estA en todos los canales -> 2 en canalA)
        var porUsuario = await ApiCliente.LeerAsync<PlantonesPaginadosResponse>(
            await _api.GetAsync($"/api/admin/colas/plantones?usuarioId={estA.UsuarioId}", admin.Token));
        Assert.Equal(2, porUsuario.Total);
        Assert.All(porUsuario.Items, i => Assert.Equal(estA.UsuarioId, i.UsuarioId));

        // Filtro combinado canalB + estB
        var combinado = await ApiCliente.LeerAsync<PlantonesPaginadosResponse>(
            await _api.GetAsync($"/api/admin/colas/plantones?canalId={canalB.Id}&usuarioId={estB.UsuarioId}", admin.Token));
        var unico = Assert.Single(combinado.Items);
        Assert.Equal(1, combinado.Total);
        Assert.Equal(propB.Id, unico.EmparejamientoId);
        Assert.Equal(MotivoPlanton.NoAsistio, unico.Motivo);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Listar_plantones_parametros_invalidos_da_400(int pagina, int tamano)
    {
        var admin = await _api.AdminAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync($"/api/admin/colas/plantones?pagina={pagina}&tamano={tamano}", admin.Token),
            HttpStatusCode.BadRequest);
    }

    // --- Listado de suspensiones ----------------------------------------------------

    [Fact]
    public async Task Listar_suspensiones_filtra_por_canal_usuario_y_vigencia()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canalA = await CrearCanalAsync(materiaId);
        var canalB = await CrearCanalAsync(materiaId);
        var estA = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var estB = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var t0 = new DateTime(2026, 8, 1, 12, 0, 0, DateTimeKind.Utc);
        var ahora = DateTime.UtcNow;

        var vigenteAEnCanalA = new SuspensionCanal
        {
            UsuarioId = estA.UsuarioId,
            CanalId = canalA.Id,
            FechaCreacion = t0.AddHours(1),
            Hasta = ahora.AddDays(10)
        };
        var vencidaAEnCanalA = new SuspensionCanal
        {
            UsuarioId = estA.UsuarioId,
            CanalId = canalA.Id,
            FechaCreacion = t0.AddHours(2),
            Hasta = ahora.AddDays(-1)
        };
        var vigenteBEnCanalA = new SuspensionCanal
        {
            UsuarioId = estB.UsuarioId,
            CanalId = canalA.Id,
            FechaCreacion = t0.AddHours(3),
            Hasta = ahora.AddDays(10)
        };
        var vigenteAEnCanalB = new SuspensionCanal
        {
            UsuarioId = estA.UsuarioId,
            CanalId = canalB.Id,
            FechaCreacion = t0.AddHours(4),
            Hasta = ahora.AddDays(10)
        };

        await _factory.ConDbAsync(async db =>
        {
            db.SuspensionesCanal.AddRange(vigenteAEnCanalA, vencidaAEnCanalA, vigenteBEnCanalA, vigenteAEnCanalB);
            await db.SaveChangesAsync();
        });

        var admin = await _api.AdminAsync();

        // Por defecto soloVigentes=true: en canalA solo las dos vigentes, la mas reciente primero
        var porCanalA = await ApiCliente.LeerAsync<SuspensionesPaginadasResponse>(
            await _api.GetAsync($"/api/admin/colas/suspensiones?canalId={canalA.Id}", admin.Token));
        Assert.Equal(2, porCanalA.Total);
        Assert.Equal(vigenteBEnCanalA.Id, porCanalA.Items[0].Id);
        Assert.Equal(vigenteAEnCanalA.Id, porCanalA.Items[1].Id);
        Assert.All(porCanalA.Items, i => Assert.True(i.Vigente));
        Assert.False(string.IsNullOrWhiteSpace(porCanalA.Items[0].UsuarioEmail));
        Assert.Equal(canalA.Nombre, porCanalA.Items[0].CanalNombre);

        // soloVigentes=false en canalA: incluye tambien la vencida
        var porCanalATodas = await ApiCliente.LeerAsync<SuspensionesPaginadasResponse>(
            await _api.GetAsync($"/api/admin/colas/suspensiones?canalId={canalA.Id}&soloVigentes=false", admin.Token));
        Assert.Equal(3, porCanalATodas.Total);
        Assert.Contains(porCanalATodas.Items, i => i.Id == vencidaAEnCanalA.Id && !i.Vigente);

        // Filtro por usuario (estA, soloVigentes=false): canalA vigente + vencida + canalB vigente
        var porUsuarioA = await ApiCliente.LeerAsync<SuspensionesPaginadasResponse>(
            await _api.GetAsync($"/api/admin/colas/suspensiones?usuarioId={estA.UsuarioId}&soloVigentes=false", admin.Token));
        Assert.Equal(3, porUsuarioA.Total);
        Assert.All(porUsuarioA.Items, i => Assert.Equal(estA.UsuarioId, i.UsuarioId));

        // Filtro combinado canalB + estA
        var combinado = await ApiCliente.LeerAsync<SuspensionesPaginadasResponse>(
            await _api.GetAsync($"/api/admin/colas/suspensiones?canalId={canalB.Id}&usuarioId={estA.UsuarioId}", admin.Token));
        var unico = Assert.Single(combinado.Items);
        Assert.Equal(1, combinado.Total);
        Assert.Equal(vigenteAEnCanalB.Id, unico.Id);
        Assert.Null(unico.LevantadaPorUsuarioId);
        Assert.Null(unico.LevantadaPorNombre);
        Assert.Null(unico.LevantadaEn);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Listar_suspensiones_parametros_invalidos_da_400(int pagina, int tamano)
    {
        var admin = await _api.AdminAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync($"/api/admin/colas/suspensiones?pagina={pagina}&tamano={tamano}", admin.Token),
            HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Listar_suspensiones_tras_levantarla_deja_de_ser_vigente_y_registra_quien_la_levanto()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var suspension = new SuspensionCanal
        {
            UsuarioId = estudiante.UsuarioId,
            CanalId = canal.Id,
            FechaCreacion = DateTime.UtcNow.AddDays(-1),
            Hasta = DateTime.UtcNow.AddDays(29)
        };

        await _factory.ConDbAsync(async db =>
        {
            db.SuspensionesCanal.Add(suspension);
            await db.SaveChangesAsync();
        });

        var admin = await _api.AdminAsync();

        // Antes de levantarla: aparece con soloVigentes por defecto
        var antes = await ApiCliente.LeerAsync<SuspensionesPaginadasResponse>(
            await _api.GetAsync($"/api/admin/colas/suspensiones?usuarioId={estudiante.UsuarioId}", admin.Token));
        var itemAntes = Assert.Single(antes.Items);
        Assert.True(itemAntes.Vigente);
        Assert.Null(itemAntes.LevantadaPorUsuarioId);

        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync($"/api/admin/suspensiones/{suspension.Id}/levantar", admin.Token, new { }),
            HttpStatusCode.OK);

        // Con soloVigentes por defecto ya no aparece
        var despuesVigentes = await ApiCliente.LeerAsync<SuspensionesPaginadasResponse>(
            await _api.GetAsync($"/api/admin/colas/suspensiones?usuarioId={estudiante.UsuarioId}", admin.Token));
        Assert.Equal(0, despuesVigentes.Total);

        // Con soloVigentes=false se ve quien y cuando la levanto
        var despuesTodas = await ApiCliente.LeerAsync<SuspensionesPaginadasResponse>(
            await _api.GetAsync(
                $"/api/admin/colas/suspensiones?usuarioId={estudiante.UsuarioId}&soloVigentes=false", admin.Token));
        var itemDespues = Assert.Single(despuesTodas.Items);
        Assert.False(itemDespues.Vigente);
        Assert.Equal(admin.UsuarioId, itemDespues.LevantadaPorUsuarioId);
        Assert.False(string.IsNullOrWhiteSpace(itemDespues.LevantadaPorNombre));
        Assert.NotNull(itemDespues.LevantadaEn);
        Assert.Equal(itemDespues.LevantadaEn, itemDespues.Hasta);
    }

    // --- Levantar suspensiones -----------------------------------------------------

    [Fact]
    public async Task Levantar_suspension_registra_admin_permite_anotarse_y_no_cuenta_plantones_anteriores()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, _, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        // El estudiante rechaza la propuesta: su entrada pasa a Cancelada y queda libre para re-anotarse tras levantar.
        await ApiCliente.AssertStatusAsync(
            await _api.RechazarEmparejamientoAsync(estudiante, propuesta.Id), HttpStatusCode.OK);

        // El rechazo paso la entrada del estudiante a Cancelada: ya no tiene entrada activa.
        var ahora = DateTime.UtcNow;
        var suspension = new SuspensionCanal
        {
            UsuarioId = estudiante.UsuarioId,
            CanalId = canal.Id,
            FechaCreacion = ahora.AddHours(-2),
            Hasta = ahora.AddDays(30)
        };

        await _factory.ConDbAsync(async db =>
        {
            // Tres plantones previos a la suspension que provocaron esa sancion
            db.Plantones.AddRange(
                new Planton
                {
                    UsuarioId = estudiante.UsuarioId,
                    CanalId = canal.Id,
                    Motivo = MotivoPlanton.NoAceptoPropuesta,
                    EmparejamientoId = propuesta.Id,
                    Fecha = ahora.AddDays(-5)
                },
                new Planton
                {
                    UsuarioId = estudiante.UsuarioId,
                    CanalId = canal.Id,
                    Motivo = MotivoPlanton.NoReconfirmo,
                    EmparejamientoId = propuesta.Id,
                    Fecha = ahora.AddDays(-4)
                },
                new Planton
                {
                    UsuarioId = estudiante.UsuarioId,
                    CanalId = canal.Id,
                    Motivo = MotivoPlanton.CancelacionTardia,
                    EmparejamientoId = propuesta.Id,
                    Fecha = ahora.AddHours(-2)
                });
            db.SuspensionesCanal.Add(suspension);
            await db.SaveChangesAsync();
        });

        // Mientras la suspension esta vigente, anotarse da 400
        await ApiCliente.AssertStatusAsync(
            await _api.AnotarseEstudianteAsync(estudiante, canal.Id, "Clínica, box 1", FranjasTodaLaSemana()),
            HttpStatusCode.BadRequest);

        // Admin levanta la suspension
        var admin = await _api.AdminAsync();
        var levantada = await ApiCliente.LeerAsync<SuspensionLevantadaResponse>(
            await _api.PostAsync($"/api/admin/suspensiones/{suspension.Id}/levantar", admin.Token, new { }));

        Assert.Equal(suspension.Id, levantada.Id);
        Assert.Equal(admin.UsuarioId, levantada.LevantadaPorUsuarioId);
        Assert.False(string.IsNullOrWhiteSpace(levantada.LevantadaPorNombre));
        Assert.Equal(levantada.LevantadaEn, levantada.Hasta);
        Assert.True(levantada.Hasta <= DateTime.UtcNow);

        // Queda persistido en DB quien y cuando la levanto
        await _factory.ConDbAsync(async db =>
        {
            var enDb = await db.SuspensionesCanal.AsNoTracking().SingleAsync(s => s.Id == suspension.Id);
            Assert.Equal(admin.UsuarioId, enDb.LevantadaPorUsuarioId);
            Assert.NotNull(enDb.LevantadaEn);
            Assert.Equal(enDb.LevantadaEn, enDb.Hasta);
        });

        // Ya puede volver a anotarse en el canal
        await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Clínica, box 1", FranjasTodaLaSemana());

        // Los 3 plantones anteriores no cuentan: los dos primeros plantones nuevos NO vuelven
        // a suspender (el conteo arranca desde FechaCreacion de la ultima suspension).
        await _factory.ConDbAsync(async db =>
        {
            var servicioPlantones = new PlantonService(
                db, new RelojSistema(), Options.Create(new ColasOptions { SancionesActivas = true }));

            Assert.Null(await servicioPlantones.RegistrarAsync(
                estudiante.UsuarioId, canal.Id, MotivoPlanton.NoAceptoPropuesta, propuesta.Id));
            Assert.Null(await servicioPlantones.RegistrarAsync(
                estudiante.UsuarioId, canal.Id, MotivoPlanton.NoReconfirmo, propuesta.Id));
            Assert.Null(await servicioPlantones.EstaSuspendidoAsync(estudiante.UsuarioId, canal.Id));

            // Recien al tercero nuevo vuelve a suspender
            var nuevaSuspension = await servicioPlantones.RegistrarAsync(
                estudiante.UsuarioId, canal.Id, MotivoPlanton.CancelacionTardia, propuesta.Id);
            Assert.NotNull(nuevaSuspension);
        });
    }

    [Fact]
    public async Task Levantar_suspension_inexistente_ya_levantada_o_vencida()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var admin = await _api.AdminAsync();

        // Inexistente -> 404
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync("/api/admin/suspensiones/999999/levantar", admin.Token, new { }),
            HttpStatusCode.NotFound);

        var vencida = new SuspensionCanal
        {
            UsuarioId = estudiante.UsuarioId,
            CanalId = canal.Id,
            FechaCreacion = DateTime.UtcNow.AddDays(-40),
            Hasta = DateTime.UtcNow.AddDays(-10)
        };
        var activa = new SuspensionCanal
        {
            UsuarioId = estudiante.UsuarioId,
            CanalId = canal.Id,
            FechaCreacion = DateTime.UtcNow.AddDays(-1),
            Hasta = DateTime.UtcNow.AddDays(29)
        };

        await _factory.ConDbAsync(async db =>
        {
            db.SuspensionesCanal.AddRange(vencida, activa);
            await db.SaveChangesAsync();
        });

        // Ya vencida -> 400
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync($"/api/admin/suspensiones/{vencida.Id}/levantar", admin.Token, new { }),
            HttpStatusCode.BadRequest);

        // Activa se levanta OK; repetirlo -> 400
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync($"/api/admin/suspensiones/{activa.Id}/levantar", admin.Token, new { }),
            HttpStatusCode.OK);
        await ApiCliente.AssertStatusAsync(
            await _api.PostAsync($"/api/admin/suspensiones/{activa.Id}/levantar", admin.Token, new { }),
            HttpStatusCode.BadRequest);
    }

    // --- Por avisar ----------------------------------------------------------------

    [Fact]
    public async Task Por_avisar_devuelve_solo_propuestas_y_reconfirmaciones_dentro_de_la_ventana()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);

        // 1) Propuesta dentro de ventana (vence en 6 h), estudiante ya acepto
        var (est1, cli1, _, propEnVentana) = await CrearPropuestaAsync(canal.Id, carreraId);
        await _api.AceptarEmparejamientoOkAsync(est1, propEnVentana.Id);

        // 2) Propuesta fuera de ventana de 24 h (vence en 48 h)
        var (_, _, _, propLejana) = await CrearPropuestaAsync(canal.Id, carreraId);

        // 3) Propuesta ya vencida (hace 1 h)
        var (_, _, _, propVencida) = await CrearPropuestaAsync(canal.Id, carreraId);

        // 4) Confirmado dentro de ventana (reconfirmarHasta en 8 h), falta paciente
        var (est4, cli4, _, confEnVentana) = await CrearPropuestaAsync(canal.Id, carreraId);
        await _api.AceptarEmparejamientoOkAsync(est4, confEnVentana.Id);
        await _api.AceptarEmparejamientoOkAsync(cli4, confEnVentana.Id);
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(est4, confEnVentana.Id), HttpStatusCode.OK);

        // 5) Confirmado dentro de ventana pero ambos ya reconfirmaron -> no hace falta avisar
        var (est5, cli5, _, confCompleta) = await CrearPropuestaAsync(canal.Id, carreraId);
        await _api.AceptarEmparejamientoOkAsync(est5, confCompleta.Id);
        await _api.AceptarEmparejamientoOkAsync(cli5, confCompleta.Id);
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(est5, confCompleta.Id), HttpStatusCode.OK);
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(cli5, confCompleta.Id), HttpStatusCode.OK);

        // 6) Confirmado fuera de ventana (reconfirmarHasta en 48 h)
        var (est6, cli6, _, confLejana) = await CrearPropuestaAsync(canal.Id, carreraId);
        await _api.AceptarEmparejamientoOkAsync(est6, confLejana.Id);
        await _api.AceptarEmparejamientoOkAsync(cli6, confLejana.Id);

        // 7) Confirmado con reconfirmacion ya vencida (hace 1 h)
        var (est7, cli7, _, confVencida) = await CrearPropuestaAsync(canal.Id, carreraId);
        await _api.AceptarEmparejamientoOkAsync(est7, confVencida.Id);
        await _api.AceptarEmparejamientoOkAsync(cli7, confVencida.Id);

        var ahora = DateTime.UtcNow;
        await _factory.ConDbAsync(async db =>
        {
            (await db.Emparejamientos.SingleAsync(e => e.Id == propEnVentana.Id)).VenceAceptacionEn = ahora.AddHours(6);
            (await db.Emparejamientos.SingleAsync(e => e.Id == propLejana.Id)).VenceAceptacionEn = ahora.AddHours(48);
            (await db.Emparejamientos.SingleAsync(e => e.Id == propVencida.Id)).VenceAceptacionEn = ahora.AddHours(-1);

            (await db.Emparejamientos.SingleAsync(e => e.Id == confEnVentana.Id)).ReconfirmarHasta = ahora.AddHours(8);
            (await db.Emparejamientos.SingleAsync(e => e.Id == confCompleta.Id)).ReconfirmarHasta = ahora.AddHours(8);
            (await db.Emparejamientos.SingleAsync(e => e.Id == confLejana.Id)).ReconfirmarHasta = ahora.AddHours(48);
            (await db.Emparejamientos.SingleAsync(e => e.Id == confVencida.Id)).ReconfirmarHasta = ahora.AddHours(-1);

            await db.SaveChangesAsync();
        });

        var admin = await _api.AdminAsync();

        var ventana24 = await ApiCliente.LeerAsync<ColasPorAvisarResponse>(
            await _api.GetAsync("/api/admin/colas/por-avisar?horas=24", admin.Token));

        var propuesta = Assert.Single(ventana24.PropuestasPorVencer, p => p.CanalId == canal.Id);
        Assert.Equal(propEnVentana.Id, propuesta.EmparejamientoId);
        Assert.Equal(est1.UsuarioId, propuesta.EstudianteId);
        Assert.Equal(cli1.UsuarioId, propuesta.ClienteId);
        Assert.Contains("@", propuesta.EstudianteEmail);
        Assert.Contains("@", propuesta.ClienteEmail);
        Assert.True(propuesta.AceptadoEstudiante);
        Assert.False(propuesta.AceptadoPaciente);

        var reconfirmacion = Assert.Single(ventana24.ReconfirmacionesProximas, r => r.CanalId == canal.Id);
        Assert.Equal(confEnVentana.Id, reconfirmacion.EmparejamientoId);
        Assert.Equal(est4.UsuarioId, reconfirmacion.EstudianteId);
        Assert.Equal(cli4.UsuarioId, reconfirmacion.ClienteId);
        Assert.Contains("@", reconfirmacion.EstudianteEmail);
        Assert.Contains("@", reconfirmacion.ClienteEmail);
        Assert.True(reconfirmacion.ReconfirmadoEstudiante);
        Assert.False(reconfirmacion.ReconfirmadoPaciente);

        // Con ventana de 72 h aparecen tambien las de 48 h, nunca las vencidas ni las ya reconfirmadas
        var ventana72 = await ApiCliente.LeerAsync<ColasPorAvisarResponse>(
            await _api.GetAsync("/api/admin/colas/por-avisar?horas=72", admin.Token));

        Assert.Equal(2, ventana72.PropuestasPorVencer.Count(p => p.CanalId == canal.Id));
        Assert.Contains(ventana72.PropuestasPorVencer, p => p.EmparejamientoId == propLejana.Id);
        Assert.DoesNotContain(ventana72.PropuestasPorVencer, p => p.EmparejamientoId == propVencida.Id);

        Assert.Equal(2, ventana72.ReconfirmacionesProximas.Count(r => r.CanalId == canal.Id));
        Assert.Contains(ventana72.ReconfirmacionesProximas, r => r.EmparejamientoId == confLejana.Id);
        Assert.DoesNotContain(ventana72.ReconfirmacionesProximas, r => r.EmparejamientoId == confCompleta.Id);
        Assert.DoesNotContain(ventana72.ReconfirmacionesProximas, r => r.EmparejamientoId == confVencida.Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(169)]
    public async Task Por_avisar_ventana_fuera_de_rango_da_400(int horas)
    {
        var admin = await _api.AdminAsync();

        await ApiCliente.AssertStatusAsync(
            await _api.GetAsync($"/api/admin/colas/por-avisar?horas={horas}", admin.Token),
            HttpStatusCode.BadRequest);
    }

    // --- Gancho interno /api/internal/colas/procesar -------------------------------

    [Fact]
    public async Task Procesar_sin_secreto_configurado_responde_404()
    {
        using var http = _factory.CreateClient();

        await ApiCliente.AssertStatusAsync(
            await http.SendAsync(CrearRequestProcesar()), HttpStatusCode.NotFound);
        await ApiCliente.AssertStatusAsync(
            await http.SendAsync(CrearRequestProcesar("cualquier-secreto")), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Procesar_con_secreto_incorrecto_o_ausente_responde_404()
    {
        using var factoryConSecreto = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Colas:SecretoProcesamiento"] = "secreto-super-seguro"
            })));
        using var http = factoryConSecreto.CreateClient();

        await ApiCliente.AssertStatusAsync(
            await http.SendAsync(CrearRequestProcesar()), HttpStatusCode.NotFound);
        await ApiCliente.AssertStatusAsync(
            await http.SendAsync(CrearRequestProcesar("secreto-equivocado")), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Procesar_con_secreto_correcto_resuelve_vencimientos_y_reempareja_en_cada_canal()
    {
        const string secreto = "secreto-cron-colas-2026";
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal1 = await CrearCanalAsync(materiaId);
        var canal2 = await CrearCanalAsync(materiaId);

        // Canal 1: propuesta vencida donde solo acepto el estudiante + otro paciente esperando
        var (est1, cli1, _, propVencida) = await CrearPropuestaAsync(canal1.Id, carreraId);
        await _api.AceptarEmparejamientoOkAsync(est1, propVencida.Id);

        var cli1Nuevo = await _api.RegistrarClienteAsync();
        var pac1Nuevo = await _api.CrearPacienteAsync(cli1Nuevo, TipoPaciente.Humano, "Paciente Reemplazo");
        await _api.AnotarsePacienteOkAsync(cli1Nuevo, canal1.Id, pac1Nuevo.Id, FranjasTodaLaSemana());

        // Canal 2: confirmado con reconfirmacion vencida donde solo reconfirmo el paciente + otro estudiante esperando
        var (est2, cli2, _, confVencido) = await CrearPropuestaAsync(canal2.Id, carreraId);
        await _api.AceptarEmparejamientoOkAsync(est2, confVencido.Id);
        await _api.AceptarEmparejamientoOkAsync(cli2, confVencido.Id);
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(cli2, confVencido.Id), HttpStatusCode.OK);

        var est2Nuevo = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        await _api.AnotarseEstudianteOkAsync(est2Nuevo, canal2.Id, "Clínica, box 9", FranjasTodaLaSemana());

        await _factory.ConDbAsync(async db =>
        {
            (await db.Emparejamientos.SingleAsync(e => e.Id == propVencida.Id)).VenceAceptacionEn = DateTime.UtcNow.AddMinutes(-5);
            (await db.Emparejamientos.SingleAsync(e => e.Id == confVencido.Id)).ReconfirmarHasta = DateTime.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();
        });

        using var factoryConSecreto = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Colas:SecretoProcesamiento"] = secreto
            })));
        using var http = factoryConSecreto.CreateClient();

        var resultado = await ApiCliente.LeerAsync<ProcesarColasResponse>(
            await http.SendAsync(CrearRequestProcesar(secreto)));
        Assert.True(resultado.CanalesProcesados >= 2);

        await _factory.ConDbAsync(async db =>
        {
            // Canal 1: propVencida cayo, cliente 1 recibio planton, est1 se re-emparejo con pac1Nuevo
            var emp1 = await db.Emparejamientos.SingleAsync(e => e.Id == propVencida.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp1.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.NoAceptado, emp1.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Paciente, emp1.ParteResponsable);

            var planton1 = await db.Plantones.SingleAsync(p => p.EmparejamientoId == propVencida.Id);
            Assert.Equal(cli1.UsuarioId, planton1.UsuarioId);

            var nuevoEmp1 = await db.Emparejamientos
                .SingleAsync(e => e.EntradaEstudiante.CanalId == canal1.Id && e.Estado == EstadoEmparejamiento.PendienteAceptacion);
            Assert.Equal(est1.UsuarioId, await db.EntradasCola
                .Where(e => e.Id == nuevoEmp1.EntradaEstudianteId)
                .Select(e => e.EstudianteId!.Value)
                .SingleAsync());
            Assert.Equal(pac1Nuevo.Id, await db.EntradasCola
                .Where(e => e.Id == nuevoEmp1.EntradaPacienteId)
                .Select(e => e.PacienteId!.Value)
                .SingleAsync());

            // Canal 2: confVencido cayo, practica cancelada, est2 recibio planton, paciente de cli2 se re-emparejo con est2Nuevo
            var emp2 = await db.Emparejamientos.SingleAsync(e => e.Id == confVencido.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp2.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.NoReconfirmo, emp2.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Estudiante, emp2.ParteResponsable);

            var practica2 = await db.PracticasClinicas.SingleAsync(p => p.EmparejamientoId == confVencido.Id);
            Assert.Equal(EstadoPracticaClinica.Cancelada, practica2.Estado);

            var planton2 = await db.Plantones.SingleAsync(p => p.EmparejamientoId == confVencido.Id);
            Assert.Equal(est2.UsuarioId, planton2.UsuarioId);

            var nuevoEmp2 = await db.Emparejamientos
                .SingleAsync(e => e.EntradaEstudiante.CanalId == canal2.Id && e.Estado == EstadoEmparejamiento.PendienteAceptacion);
            Assert.Equal(est2Nuevo.UsuarioId, await db.EntradasCola
                .Where(e => e.Id == nuevoEmp2.EntradaEstudianteId)
                .Select(e => e.EstudianteId!.Value)
                .SingleAsync());
        });
    }
}
