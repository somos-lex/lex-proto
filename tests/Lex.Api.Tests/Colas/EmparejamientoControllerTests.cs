using System.Net;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas;
using Lex.Api.Features.Colas.Canales;
using Lex.Api.Features.Colas.Emparejamientos;
using Lex.Api.Features.Colas.Entradas;
using Lex.Api.Features.Colas.Motor;
using Lex.Api.Features.Colas.Sanciones;
using Lex.Api.Features.Materias;
using Lex.Api.Features.Pacientes;
using Lex.Api.Features.Servicios.Shared;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Tests.Colas;

// Ticket 06: aceptacion, reconfirmacion y caidas de un Emparejamiento ya propuesto por el
// motor (ticket 05). Cubre GET /api/emparejamientos/mios y POST .../aceptar|rechazar|reconfirmar,
// la tabla de caidas y de plantones de confirmaciones-sanciones (con el interruptor de
// sanciones apagado Y prendido), y los vencimientos (al leer y dentro del procesamiento).
[Collection(ApiCollection.Nombre)]
public class EmparejamientoControllerTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public EmparejamientoControllerTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    // --- Arranque de escenarios --------------------------------------------------------

    // "Periodoncia" esta sembrada con AnioMinimo = 4 (ver DbSeeder), igual que en los demas
    // tests de Colas.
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

    // Toda la semana, bien amplia: cualquier par de entradas con esta franja encuentra
    // horario en comun sin importar que dia es "ahora" cuando corre el test (mismo criterio
    // que ProcesadorCanalTests).
    private static List<FranjaRequest> FranjasTodaLaSemana() =>
        Enum.GetValues<DiaSemana>()
            .Select(d => new FranjaRequest(d, new TimeOnly(0, 0), new TimeOnly(23, 30)))
            .ToList();

    // Anota a un estudiante y a un paciente en el canal (franjas amplias): el motor los
    // empareja de inmediato. Devuelve la propuesta PendienteAceptacion vista por el estudiante.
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
        Assert.Equal(EstadoEmparejamiento.PendienteAceptacion, propuesta.Estado);

        return (estudiante, cliente, paciente, propuesta);
    }

    // Simula que el plazo de aceptacion ya paso, sin depender de un reloj inyectado: como el
    // motor compara VenceAceptacionEn contra el reloj REAL (RelojSistema via DI), alcanza con
    // adelantar la columna al pasado.
    private Task ForzarVencimientoAceptacionAsync(int idEmparejamiento) =>
        _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == idEmparejamiento);
            emp.VenceAceptacionEn = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        });

    private Task ForzarVencimientoReconfirmacionAsync(int idEmparejamiento) =>
        _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == idEmparejamiento);
            emp.ReconfirmarHasta = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        });

    // Los mismos servicios que la DI real, pero con un ColasOptions propio: la unica forma
    // de ejercitar el interruptor de sanciones prendido, porque el host de tests (LexApiFactory)
    // no lo expone por configuracion y el real siempre sale apagado (ver Program.cs).
    private static (IPlantonService Plantones, IProcesadorCanal Procesador, IEmparejamientoService Emparejamientos)
        ConstruirServicios(AppDbContext db, ColasOptions opciones)
    {
        var reloj = new RelojSistema();
        var opcionesEnvueltas = Options.Create(opciones);
        var plantones = new PlantonService(db, reloj, opcionesEnvueltas);
        var validadorEstudiante = new ServicioPublicacionValidator(db);
        var validadorMateria = new MateriaHabilitadaValidator(db);
        var procesador = new ProcesadorCanal(reloj, opcionesEnvueltas, plantones, validadorEstudiante, validadorMateria);
        var emparejamientos = new EmparejamientoService(db, reloj, opcionesEnvueltas, plantones, procesador);
        return (plantones, procesador, emparejamientos);
    }

    // Resuelve los vencimientos del canal del emparejamiento (via la lectura de "mias"),
    // con el interruptor de sanciones en el valor pedido.
    private Task ResolverConSancionesAsync(int usuarioId, bool sancionesActivas) =>
        _factory.ConDbAsync(async db =>
        {
            var opciones = new ColasOptions { SancionesActivas = sancionesActivas };
            var (_, _, emparejamientos) = ConstruirServicios(db, opciones);
            await emparejamientos.ListarMiasAsync(usuarioId);
        });

    // --- Camino feliz -------------------------------------------------------------------

    [Fact]
    public async Task Camino_feliz_completo_hasta_confirmado_y_reconfirmacion()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, duracionMinutos: 45);
        var (estudiante, cliente, paciente, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        var entradaAntes = Assert.Single(await _api.ListarEntradasMiasAsync(estudiante));
        var fechaIngresoOriginal = entradaAntes.FechaIngreso;

        var trasEstudiante = await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta.Id);
        Assert.Equal(EstadoEmparejamiento.PendienteAceptacion, trasEstudiante.Estado);
        Assert.True(trasEstudiante.Acepte);
        Assert.False(trasEstudiante.AceptoElOtro);

        var trasCliente = await _api.AceptarEmparejamientoOkAsync(cliente, propuesta.Id);
        Assert.Equal(EstadoEmparejamiento.Confirmado, trasCliente.Estado);
        Assert.True(trasCliente.Acepte);
        Assert.True(trasCliente.AceptoElOtro);
        Assert.NotNull(trasCliente.PracticaClinicaId);
        Assert.NotNull(trasCliente.ReconfirmarHasta);
        Assert.Equal(trasCliente.FechaHoraPropuesta.AddHours(-24), trasCliente.ReconfirmarHasta);

        await _factory.ConDbAsync(async db =>
        {
            var practica = await db.PracticasClinicas
                .Include(p => p.Inscripciones)
                .SingleAsync(p => p.EmparejamientoId == propuesta.Id);

            Assert.Equal(EstadoPracticaClinica.Cubierta, practica.Estado);
            Assert.Equal(canal.DuracionMinutos, practica.DuracionMinutos);
            Assert.Equal(estudiante.UsuarioId, practica.EstudianteId);
            Assert.Equal(materiaId, practica.MateriaId);

            var inscripcion = Assert.Single(practica.Inscripciones);
            Assert.Equal(EstadoInscripcionPractica.Inscripta, inscripcion.Estado);
            Assert.Equal(cliente.UsuarioId, inscripcion.ClienteId);
            Assert.Equal(paciente.Id, inscripcion.PacienteId);
            Assert.True(inscripcion.RequisitosAceptados);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Emparejada, entradaEstudiante.Estado);
            Assert.Equal(fechaIngresoOriginal, entradaEstudiante.FechaIngreso);

            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Emparejada, entradaPaciente.Estado);
        });

        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(estudiante, propuesta.Id), HttpStatusCode.OK);
        var final = await ApiCliente.LeerAsync<EmparejamientoResponse>(
            await _api.ReconfirmarEmparejamientoAsync(cliente, propuesta.Id));

        Assert.Equal(EstadoEmparejamiento.Confirmado, final.Estado);
        Assert.True(final.Reconfirme);
        Assert.True(final.ReconfirmoElOtro);
    }

    [Fact]
    public async Task Aceptaciones_simultaneas_de_las_dos_partes_llegan_a_confirmado()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        var respuestas = await Task.WhenAll(
            _api.AceptarEmparejamientoAsync(estudiante, propuesta.Id),
            _api.AceptarEmparejamientoAsync(cliente, propuesta.Id));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Confirmado, emp.Estado);
            Assert.NotNull(emp.AceptadoEstudianteEn);
            Assert.NotNull(emp.AceptadoPacienteEn);

            Assert.Equal(1, await db.PracticasClinicas.CountAsync(p => p.EmparejamientoId == propuesta.Id));
        });
    }

    // --- Tabla de caidas y de plantones, apagado y prendido ------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Vencimiento_de_aceptacion_si_solo_acepto_el_estudiante_el_paciente_recibe_planton(bool sancionesActivas)
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta.Id);
        await ForzarVencimientoAceptacionAsync(propuesta.Id);
        await ResolverConSancionesAsync(estudiante.UsuarioId, sancionesActivas);

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.NoAceptado, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Paciente, emp.ParteResponsable);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Esperando, entradaEstudiante.Estado);

            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaPaciente.Estado);

            var planton = await db.Plantones.SingleAsync(p => p.CanalId == canal.Id);
            Assert.Equal(cliente.UsuarioId, planton.UsuarioId);
            Assert.Equal(MotivoPlanton.NoAceptoPropuesta, planton.Motivo);

            Assert.Empty(await db.SuspensionesCanal.Where(s => s.CanalId == canal.Id).ToListAsync());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Vencimiento_de_aceptacion_si_solo_acepto_el_paciente_el_estudiante_recibe_planton(bool sancionesActivas)
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await _api.AceptarEmparejamientoOkAsync(cliente, propuesta.Id);
        await ForzarVencimientoAceptacionAsync(propuesta.Id);
        await ResolverConSancionesAsync(cliente.UsuarioId, sancionesActivas);

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.NoAceptado, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Estudiante, emp.ParteResponsable);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaEstudiante.Estado);

            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Esperando, entradaPaciente.Estado);

            var planton = await db.Plantones.SingleAsync(p => p.CanalId == canal.Id);
            Assert.Equal(estudiante.UsuarioId, planton.UsuarioId);
            Assert.Equal(MotivoPlanton.NoAceptoPropuesta, planton.Motivo);

            Assert.Empty(await db.SuspensionesCanal.Where(s => s.CanalId == canal.Id).ToListAsync());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Vencimiento_de_aceptacion_si_nadie_acepto_las_dos_partes_reciben_planton_y_nadie_vuelve(bool sancionesActivas)
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await ForzarVencimientoAceptacionAsync(propuesta.Id);
        await ResolverConSancionesAsync(estudiante.UsuarioId, sancionesActivas);

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.NoAceptado, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Ambos, emp.ParteResponsable);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaEstudiante.Estado);

            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaPaciente.Estado);

            var plantones = await db.Plantones.Where(p => p.CanalId == canal.Id).ToListAsync();
            Assert.Equal(2, plantones.Count);
            Assert.Contains(plantones, p => p.UsuarioId == estudiante.UsuarioId);
            Assert.Contains(plantones, p => p.UsuarioId == cliente.UsuarioId);
            Assert.All(plantones, p => Assert.Equal(MotivoPlanton.NoAceptoPropuesta, p.Motivo));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rechazo_explicito_no_genera_planton_y_el_otro_vuelve_a_esperando(bool sancionesActivas)
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await _factory.ConDbAsync(async db =>
        {
            var opciones = new ColasOptions { SancionesActivas = sancionesActivas };
            var (_, _, emparejamientos) = ConstruirServicios(db, opciones);
            await emparejamientos.RechazarAsync(estudiante.UsuarioId, propuesta.Id);
        });

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.Rechazado, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Estudiante, emp.ParteResponsable);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaEstudiante.Estado);

            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Esperando, entradaPaciente.Estado);

            Assert.Empty(await db.Plantones.Where(p => p.CanalId == canal.Id).ToListAsync());
            Assert.Empty(await db.SuspensionesCanal.Where(s => s.CanalId == canal.Id).ToListAsync());
        });
    }

    // --- CaerAsync reutilizable (ticket 07): Cancelado (tardio) vs CanceladoAnticipado -------

    // CaerAsync es el gancho que reutiliza PracticaService/InscripcionService (ticket 07) para
    // cancelar un turno ya confirmado. El motivo que elijan (Cancelado o CanceladoAnticipado)
    // es lo unico que decide si hay planton: CaerAsync no vuelve a mirar reconfirmaciones ni
    // horarios, confia en que el llamador ya hizo esa cuenta (confirmaciones-sanciones).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaerAsync_con_Cancelado_aplica_planton_tardio_a_quien_cancela_y_el_otro_vuelve_a_esperando(
        bool sancionesActivas)
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta.Id);
        await _api.AceptarEmparejamientoOkAsync(cliente, propuesta.Id);

        await _factory.ConDbAsync(async db =>
        {
            var opciones = new ColasOptions { SancionesActivas = sancionesActivas };
            var (_, _, emparejamientos) = ConstruirServicios(db, opciones);
            await emparejamientos.CaerAsync(
                propuesta.Id, MotivoCaidaEmparejamiento.Cancelado, ParteResponsableCaida.Estudiante);
        });

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.Cancelado, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Estudiante, emp.ParteResponsable);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaEstudiante.Estado);

            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Esperando, entradaPaciente.Estado);

            var practica = await db.PracticasClinicas
                .Include(p => p.Inscripciones)
                .SingleAsync(p => p.EmparejamientoId == propuesta.Id);
            Assert.Equal(EstadoPracticaClinica.Cancelada, practica.Estado);
            Assert.Equal(EstadoInscripcionPractica.Cancelada, Assert.Single(practica.Inscripciones).Estado);

            var planton = await db.Plantones.SingleAsync(p => p.CanalId == canal.Id);
            Assert.Equal(estudiante.UsuarioId, planton.UsuarioId);
            Assert.Equal(MotivoPlanton.CancelacionTardia, planton.Motivo);
        });
    }

    [Fact]
    public async Task CaerAsync_con_CanceladoAnticipado_no_genera_planton_y_el_otro_vuelve_a_esperando()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta.Id);
        await _api.AceptarEmparejamientoOkAsync(cliente, propuesta.Id);

        await _factory.ConDbAsync(async db =>
        {
            var (_, _, emparejamientos) = ConstruirServicios(db, new ColasOptions());
            // El paciente cancela antes de reconfirmar: pierde el lugar, pero sin planton.
            await emparejamientos.CaerAsync(
                propuesta.Id, MotivoCaidaEmparejamiento.CanceladoAnticipado, ParteResponsableCaida.Paciente);
        });

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.CanceladoAnticipado, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Paciente, emp.ParteResponsable);

            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaPaciente.Estado);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Esperando, entradaEstudiante.Estado);

            var practica = await db.PracticasClinicas.SingleAsync(p => p.EmparejamientoId == propuesta.Id);
            Assert.Equal(EstadoPracticaClinica.Cancelada, practica.Estado);

            Assert.Empty(await db.Plantones.Where(p => p.CanalId == canal.Id).ToListAsync());
            Assert.Empty(await db.SuspensionesCanal.Where(s => s.CanalId == canal.Id).ToListAsync());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Vencimiento_de_reconfirmacion_cancela_la_practica_y_aplica_planton_a_quien_no_reconfirmo(bool sancionesActivas)
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta.Id);
        await _api.AceptarEmparejamientoOkAsync(cliente, propuesta.Id);

        // El estudiante reconfirma; el cliente (dueño del paciente) no.
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(estudiante, propuesta.Id), HttpStatusCode.OK);

        await ForzarVencimientoReconfirmacionAsync(propuesta.Id);
        await ResolverConSancionesAsync(estudiante.UsuarioId, sancionesActivas);

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.NoReconfirmo, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Paciente, emp.ParteResponsable);

            var practica = await db.PracticasClinicas
                .Include(p => p.Inscripciones)
                .SingleAsync(p => p.EmparejamientoId == propuesta.Id);
            Assert.Equal(EstadoPracticaClinica.Cancelada, practica.Estado);
            Assert.NotNull(practica.FechaCancelacion);

            var inscripcion = Assert.Single(practica.Inscripciones);
            Assert.Equal(EstadoInscripcionPractica.Cancelada, inscripcion.Estado);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Esperando, entradaEstudiante.Estado);

            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaPaciente.Estado);

            var planton = await db.Plantones.SingleAsync(p => p.CanalId == canal.Id);
            Assert.Equal(cliente.UsuarioId, planton.UsuarioId);
            Assert.Equal(MotivoPlanton.NoReconfirmo, planton.Motivo);
        });
    }

    // --- Fix (ticket 07): las dos reconfirmaciones hechas no vencen -----------------------

    // Antes del fix, esto reventaba: ResolverVencimientosEmparejamientoAsync llamaba a
    // PorReconfirmacionVencida sin mirar si las dos partes ya habian reconfirmado, y esa
    // funcion asume que no (lanza InvalidOperationException si las dos lo hicieron). Como
    // nada marcaba el Emparejamiento como Realizado antes de la asistencia (eso lo agrega
    // recien PracticaService en el ticket 07), un Confirmado con las dos reconfirmaciones
    // hechas quedaba viviendo en esa zona gris -pasada la ventana, practica todavia sin
    // asistencia- donde CUALQUIER otra operacion sobre el mismo canal lo hacia explotar.
    [Fact]
    public async Task Las_dos_reconfirmaciones_hechas_el_emparejamiento_no_cae_aunque_venza_la_ventana_y_otra_operacion_toque_el_canal()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta.Id);
        await _api.AceptarEmparejamientoOkAsync(cliente, propuesta.Id);
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(estudiante, propuesta.Id), HttpStatusCode.OK);
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(cliente, propuesta.Id), HttpStatusCode.OK);

        await ForzarVencimientoReconfirmacionAsync(propuesta.Id);

        // Otra operacion sobre el MISMO canal, sin relacion con este emparejamiento: dispara
        // ProcesadorCanal.ProcesarAsync igual que cualquier anotacion/cancelacion/lectura.
        var otroEstudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        await ApiCliente.AssertStatusAsync(
            await _api.AnotarseEstudianteAsync(otroEstudiante, canal.Id, "Box otro", FranjasTodaLaSemana()),
            HttpStatusCode.Created);

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Confirmado, emp.Estado);
            Assert.Null(emp.MotivoCaida);
        });
    }

    // Continuacion del test anterior: una vez que la ventana vencio con las dos
    // reconfirmaciones hechas, una cancelacion POSTERIOR (ticket 07, via CaerAsync) sigue
    // aplicando Cancelado con planton para quien cancela con normalidad.
    [Fact]
    public async Task Cancelacion_posterior_a_las_dos_reconfirmaciones_y_al_vencimiento_de_la_ventana_aplica_Cancelado_con_planton()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta.Id);
        await _api.AceptarEmparejamientoOkAsync(cliente, propuesta.Id);
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(estudiante, propuesta.Id), HttpStatusCode.OK);
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(cliente, propuesta.Id), HttpStatusCode.OK);

        await ForzarVencimientoReconfirmacionAsync(propuesta.Id);

        await _factory.ConDbAsync(async db =>
        {
            var (_, _, emparejamientos) = ConstruirServicios(db, new ColasOptions());
            await emparejamientos.CaerAsync(
                propuesta.Id, MotivoCaidaEmparejamiento.Cancelado, ParteResponsableCaida.Estudiante);
        });

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.Cancelado, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Estudiante, emp.ParteResponsable);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaEstudiante.Estado);

            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Esperando, entradaPaciente.Estado);

            var planton = await db.Plantones.SingleAsync(p => p.CanalId == canal.Id);
            Assert.Equal(estudiante.UsuarioId, planton.UsuarioId);
            Assert.Equal(MotivoPlanton.CancelacionTardia, planton.Motivo);
        });
    }

    // Prueba de integracion de punta a punta: que la caida de un Emparejamiento (ticket 06)
    // efectivamente dispara la suspension a la tercera falta (ticket 03), via el nuevo
    // RegistrarSinGuardarAsync. La aritmetica de la ventana/umbral ya la cubre SancionesColasTests.
    [Fact]
    public async Task Interruptor_prendido_tres_vencimientos_de_aceptacion_del_mismo_estudiante_en_el_mismo_canal_suspenden()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        for (var i = 0; i < 3; i++)
        {
            await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, $"Box {i}", FranjasTodaLaSemana());

            var cliente = await _api.RegistrarClienteAsync();
            var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, $"Paciente {i}");
            await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, FranjasTodaLaSemana());

            var propuesta = Assert.Single(
                await _api.ListarEmparejamientosMiosAsync(estudiante),
                e => e.Estado == EstadoEmparejamiento.PendienteAceptacion);
            await ForzarVencimientoAceptacionAsync(propuesta.Id);
            await ResolverConSancionesAsync(estudiante.UsuarioId, sancionesActivas: true);
        }

        await _factory.ConDbAsync(async db =>
        {
            var plantonesEstudiante = await db.Plantones
                .CountAsync(p => p.UsuarioId == estudiante.UsuarioId && p.CanalId == canal.Id);
            Assert.Equal(3, plantonesEstudiante);

            var suspension = await db.SuspensionesCanal
                .SingleAsync(s => s.UsuarioId == estudiante.UsuarioId && s.CanalId == canal.Id);
            Assert.True(suspension.Hasta > DateTime.UtcNow);
        });
    }

    // --- Quien cumplio vuelve a la cola y se empareja de nuevo ---------------------------

    [Fact]
    public async Task Quien_cumplio_vuelve_con_su_fecha_ingreso_original_y_se_empareja_de_nuevo_si_hay_alguien_compatible()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente1, _, propuesta1) = await CrearPropuestaAsync(canal.Id, carreraId);

        var fechaIngresoOriginal = Assert.Single(await _api.ListarEntradasMiasAsync(estudiante)).FechaIngreso;

        // El estudiante acepta (cumple); el cliente1 (paciente) no.
        await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta1.Id);

        // Un segundo paciente, compatible, se anota mientras el estudiante esta EnPropuesta:
        // queda Esperando porque no hay ningun estudiante libre todavia.
        var cliente2 = await _api.RegistrarClienteAsync();
        var paciente2 = await _api.CrearPacienteAsync(cliente2, TipoPaciente.Humano, "Paciente 2");
        await _api.AnotarsePacienteOkAsync(cliente2, canal.Id, paciente2.Id, FranjasTodaLaSemana());

        await ForzarVencimientoAceptacionAsync(propuesta1.Id);

        // Se resuelve al leer: ni aceptar, ni rechazar, ni reconfirmar.
        var mias = await _api.ListarEmparejamientosMiosAsync(estudiante);

        var caido = Assert.Single(mias, e => e.Estado == EstadoEmparejamiento.Caido);
        Assert.Equal(MotivoCaidaEmparejamiento.NoAceptado, caido.MotivoCaida);
        Assert.Equal(ParteResponsableCaida.Paciente, caido.ParteResponsable);

        var nuevo = Assert.Single(mias, e => e.Estado == EstadoEmparejamiento.PendienteAceptacion);
        Assert.Equal("Paciente 2", nuevo.PacienteNombre);

        await _factory.ConDbAsync(async db =>
        {
            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.EnPropuesta, entradaEstudiante.Estado);
            Assert.Equal(fechaIngresoOriginal, entradaEstudiante.FechaIngreso);

            var entradaPaciente1 = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente1.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaPaciente1.Estado);
        });
    }

    // --- Vencimientos: al leer y dentro del procesamiento ---------------------------------

    [Fact]
    public async Task Vencimiento_de_aceptacion_se_resuelve_al_leer_mias()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, _, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await ForzarVencimientoAceptacionAsync(propuesta.Id);

        // Directo en la base todavia dice PendienteAceptacion: nadie tocó el canal desde que
        // vencio la propuesta.
        await _factory.ConDbAsync(async db =>
        {
            var antes = await db.Emparejamientos.AsNoTracking().SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.PendienteAceptacion, antes.Estado);
        });

        var mias = await _api.ListarEmparejamientosMiosAsync(estudiante);
        var resuelto = Assert.Single(mias);
        Assert.Equal(EstadoEmparejamiento.Caido, resuelto.Estado);
        Assert.Equal(MotivoCaidaEmparejamiento.NoAceptado, resuelto.MotivoCaida);
    }

    [Fact]
    public async Task Vencimiento_de_aceptacion_se_resuelve_dentro_del_procesamiento_sin_pasar_por_la_lectura()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (_, _, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await ForzarVencimientoAceptacionAsync(propuesta.Id);

        // Otra operacion sobre el MISMO canal, sin relacion con este emparejamiento: un
        // tercer estudiante anotandose. Dispara ProcesadorCanal.ProcesarAsync, que tiene que
        // resolver el vencimiento de arriba sin que nadie haya leido /mios.
        var otroEstudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        await _api.AnotarseEstudianteOkAsync(otroEstudiante, canal.Id, "Box otro", FranjasTodaLaSemana());

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == propuesta.Id);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.NoAceptado, emp.MotivoCaida);
        });
    }

    // --- Fuera de estado / ajeno -----------------------------------------------------------

    [Fact]
    public async Task Rechazar_un_emparejamiento_ya_confirmado_falla_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, cliente, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta.Id);
        await _api.AceptarEmparejamientoOkAsync(cliente, propuesta.Id);

        var respuesta = await _api.RechazarEmparejamientoAsync(estudiante, propuesta.Id);
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Reconfirmar_un_emparejamiento_todavia_pendiente_de_aceptacion_falla_400()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (estudiante, _, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        var respuesta = await _api.ReconfirmarEmparejamientoAsync(estudiante, propuesta.Id);
        await ApiCliente.AssertStatusAsync(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Operar_un_emparejamiento_ajeno_responde_404()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var (_, _, _, propuesta) = await CrearPropuestaAsync(canal.Id, carreraId);

        var otroEstudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        await ApiCliente.AssertStatusAsync(
            await _api.AceptarEmparejamientoAsync(otroEstudiante, propuesta.Id), HttpStatusCode.NotFound);
        await ApiCliente.AssertStatusAsync(
            await _api.RechazarEmparejamientoAsync(otroEstudiante, propuesta.Id), HttpStatusCode.NotFound);
        await ApiCliente.AssertStatusAsync(
            await _api.ReconfirmarEmparejamientoAsync(otroEstudiante, propuesta.Id), HttpStatusCode.NotFound);
    }
}
