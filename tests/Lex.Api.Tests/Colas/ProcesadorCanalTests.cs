using System.Net;
using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas;
using Lex.Api.Features.Colas.Entradas;
using Lex.Api.Features.Colas.Motor;
using Lex.Api.Features.Colas.Sanciones;
using Lex.Api.Features.Materias;
using Lex.Api.Features.Servicios.Shared;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Tests.Colas;

// Ticket 05: motor de emparejamiento (IProcesadorCanal / ProcesadorCanal). Dos formas de
// ejercitarlo:
//  - Por HTTP (anotarse), con franjas bien amplias para que el resultado no dependa de que
//    dia/hora es "ahora" quando corren los tests (reloj real, RelojSistema via DI).
//  - Invocando ProcesadorCanal directamente con un reloj fijo, para los escenarios que
//    necesitan un "ahora" exacto (anticipacion minima, horizonte, choques con horarios
//    puntuales). Entradas armadas directo en la base, mismo criterio que
//    SancionesColasTests para los emparejamientos que la API todavia no sabe crear (eso es
//    el ticket 06: aceptar/rechazar/reconfirmar).
[Collection(ApiCollection.Nombre)]
public class ProcesadorCanalTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public ProcesadorCanalTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private sealed class RelojFijo : IReloj
    {
        public RelojFijo(DateTime inicioUtc) => AhoraUtc = DateTime.SpecifyKind(inicioUtc, DateTimeKind.Utc);
        public DateTime AhoraUtc { get; set; }
    }

    // --- Arranque de escenarios ------------------------------------------------------------

    // "Periodoncia" esta sembrada con AnioMinimo = 4 (ver DbSeeder), igual que en
    // EntradaControllerTests.
    private async Task<(int MateriaId, int CarreraId)> MateriaPeriodonciaAsync()
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        return (materia.Id, materia.CarreraId);
    }

    private async Task<Actor> AdminAsync() => await _api.AdminAsync();

    private async Task<Lex.Api.Features.Colas.Canales.CanalResponse> CrearCanalAsync(
        int materiaId, int duracionMinutos = 60)
    {
        var admin = await AdminAsync();
        return await _api.CrearCanalOkAsync(
            admin, materiaId, $"Canal {Guid.NewGuid():N}", TipoPaciente.Humano, duracionMinutos);
    }

    // Toda la semana, bien amplia: cualquier par de entradas con esta franja encuentra
    // horario en comun sin importar que dia es "ahora" cuando corre el test.
    private static List<FranjaRequest> FranjasTodaLaSemana() =>
        Enum.GetValues<DiaSemana>()
            .Select(d => new FranjaRequest(d, new TimeOnly(0, 0), new TimeOnly(23, 30)))
            .ToList();

    private static List<FranjaRequest> FranjasLunesASabado() =>
        new[] { DiaSemana.Lunes, DiaSemana.Martes, DiaSemana.Miercoles, DiaSemana.Jueves, DiaSemana.Viernes, DiaSemana.Sabado }
            .Select(d => new FranjaRequest(d, new TimeOnly(0, 0), new TimeOnly(23, 30)))
            .ToList();

    // --- Entradas armadas directo en la base (para los escenarios con reloj fijo) ----------

    private async Task<EntradaCola> CrearEntradaEstudianteDirectaAsync(
        int canalId, int estudianteId, DateTime fechaIngreso, string lugar, List<FranjaRequest> franjas)
    {
        var entrada = new EntradaCola
        {
            CanalId = canalId,
            Lado = LadoEntradaCola.Estudiante,
            EstudianteId = estudianteId,
            Estado = EstadoEntradaCola.Esperando,
            FechaIngreso = fechaIngreso,
            VenceEn = fechaIngreso.AddDays(45),
            Lugar = lugar,
            Franjas = AFranjaEntrada(franjas)
        };

        await _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(entrada);
            await db.SaveChangesAsync();
        });

        return entrada;
    }

    private async Task<EntradaCola> CrearEntradaPacienteDirectaAsync(
        int canalId, int clienteId, int pacienteId, DateTime fechaIngreso, List<FranjaRequest> franjas)
    {
        var entrada = new EntradaCola
        {
            CanalId = canalId,
            Lado = LadoEntradaCola.Paciente,
            ClienteId = clienteId,
            PacienteId = pacienteId,
            Estado = EstadoEntradaCola.Esperando,
            FechaIngreso = fechaIngreso,
            VenceEn = fechaIngreso.AddDays(45),
            RequisitosAceptados = true,
            FechaAceptacionRequisitos = fechaIngreso,
            Franjas = AFranjaEntrada(franjas)
        };

        await _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(entrada);
            await db.SaveChangesAsync();
        });

        return entrada;
    }

    private static List<FranjaEntrada> AFranjaEntrada(List<FranjaRequest> franjas) =>
        franjas.Select(f => new FranjaEntrada { DiaSemana = f.DiaSemana, HoraInicio = f.HoraInicio, HoraFin = f.HoraFin }).ToList();

    // Primera vez, desde "desdeUtc", que cae ese dia de la semana a esa hora local argentina.
    private static DateTime PrimeraOcurrenciaDesde(DateTime desdeUtc, DiaSemana dia, TimeOnly horaLocal)
    {
        var fecha = DateOnly.FromDateTime(HorarioArgentina.AHoraLocal(desdeUtc));
        while (HorarioArgentina.DiaSemanaDe(fecha) != dia)
            fecha = fecha.AddDays(1);

        var candidato = HorarioArgentina.ALocalUtc(fecha, horaLocal);
        return candidato >= desdeUtc ? candidato : candidato.AddDays(7);
    }

    // Corre el motor directo, con reloj fijo, y hace el unico SaveChanges de la operacion
    // (mismo criterio que EntradaService: el procesador no guarda por su cuenta).
    private static async Task EjecutarProcesadorAsync(RelojFijo reloj, ColasOptions opciones, int canalId, AppDbContext db)
    {
        var opcionesEnvueltas = Options.Create(opciones);
        var plantones = new PlantonService(db, reloj, opcionesEnvueltas);
        var validadorEstudiante = new ServicioPublicacionValidator(db);
        var validadorMateria = new MateriaHabilitadaValidator(db);
        var procesador = new ProcesadorCanal(reloj, opcionesEnvueltas, plantones, validadorEstudiante, validadorMateria);

        await procesador.ProcesarAsync(db, canalId);
        await db.SaveChangesAsync();
    }

    // --- El ejemplo del dueño --------------------------------------------------------------

    [Fact]
    public async Task Ejemplo_del_dueno_dos_estudiantes_y_tres_pacientes_el_tercero_espera_y_luego_se_empareja()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var franjaAmplia = FranjasTodaLaSemana();

        var estudiante1 = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var entradaEst1 = await _api.AnotarseEstudianteOkAsync(estudiante1, canal.Id, "Box 1", franjaAmplia);

        var cliente1 = await _api.RegistrarClienteAsync();
        var paciente1 = await _api.CrearPacienteAsync(cliente1, TipoPaciente.Humano, "Paciente 1");
        var entradaPac1 = await _api.AnotarsePacienteOkAsync(cliente1, canal.Id, paciente1.Id, franjaAmplia);

        var cliente2 = await _api.RegistrarClienteAsync();
        var paciente2 = await _api.CrearPacienteAsync(cliente2, TipoPaciente.Humano, "Paciente 2");
        var entradaPac2 = await _api.AnotarsePacienteOkAsync(cliente2, canal.Id, paciente2.Id, franjaAmplia);

        var cliente3 = await _api.RegistrarClienteAsync();
        var paciente3 = await _api.CrearPacienteAsync(cliente3, TipoPaciente.Humano, "Paciente 3");
        var entradaPac3 = await _api.AnotarsePacienteOkAsync(cliente3, canal.Id, paciente3.Id, franjaAmplia);

        // En este punto: estudiante1 ya se emparejo con paciente1 (unico estudiante esperando
        // cuando se anoto paciente1). paciente2 y paciente3 quedaron esperando: no habia
        // ningun estudiante libre cuando se anotaron.
        await _factory.ConDbAsync(async db =>
        {
            var e1 = await db.EntradasCola.SingleAsync(e => e.Id == entradaEst1.Id);
            var p1 = await db.EntradasCola.SingleAsync(e => e.Id == entradaPac1.Id);
            var p2 = await db.EntradasCola.SingleAsync(e => e.Id == entradaPac2.Id);
            var p3 = await db.EntradasCola.SingleAsync(e => e.Id == entradaPac3.Id);

            Assert.Equal(EstadoEntradaCola.EnPropuesta, e1.Estado);
            Assert.Equal(EstadoEntradaCola.EnPropuesta, p1.Estado);
            Assert.Equal(EstadoEntradaCola.Esperando, p2.Estado);
            Assert.Equal(EstadoEntradaCola.Esperando, p3.Estado);

            var emp1 = await db.Emparejamientos.SingleAsync(em => em.EntradaEstudiante.CanalId == canal.Id);
            Assert.Equal(e1.Id, emp1.EntradaEstudianteId);
            Assert.Equal(p1.Id, emp1.EntradaPacienteId);
        });

        // Se anota una tercera estudiante: se empareja con paciente2 (el mas antiguo de los
        // dos que seguian esperando); paciente3 sigue esperando.
        var estudiante2 = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var entradaEst2 = await _api.AnotarseEstudianteOkAsync(estudiante2, canal.Id, "Box 2", franjaAmplia);

        await _factory.ConDbAsync(async db =>
        {
            var e2 = await db.EntradasCola.SingleAsync(e => e.Id == entradaEst2.Id);
            var p2 = await db.EntradasCola.SingleAsync(e => e.Id == entradaPac2.Id);
            var p3 = await db.EntradasCola.SingleAsync(e => e.Id == entradaPac3.Id);

            Assert.Equal(EstadoEntradaCola.EnPropuesta, e2.Estado);
            Assert.Equal(EstadoEntradaCola.EnPropuesta, p2.Estado);
            Assert.Equal(EstadoEntradaCola.Esperando, p3.Estado);

            var emp2 = await db.Emparejamientos.SingleAsync(em => em.EntradaEstudianteId == e2.Id);
            Assert.Equal(p2.Id, emp2.EntradaPacienteId);

            Assert.Equal(2, await db.Emparejamientos.CountAsync(em => em.EntradaEstudiante.CanalId == canal.Id));
        });
    }

    // --- Orden entre compatibles -------------------------------------------------------------

    [Fact]
    public async Task La_entrada_mas_antigua_sin_franja_en_comun_no_traba_a_la_siguiente()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);

        // Solo domingo: no tiene ningun dia en comun con la franja de abajo (lunes a sabado).
        var franjaSoloDomingo = ApiCliente.UnaFranja(DiaSemana.Domingo, new TimeOnly(8, 0), new TimeOnly(9, 0));
        var franjaLunesASabado = FranjasLunesASabado();

        var estudianteA = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var entradaA = await _api.AnotarseEstudianteOkAsync(estudianteA, canal.Id, "Box A", franjaSoloDomingo);

        var estudianteB = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var entradaB = await _api.AnotarseEstudianteOkAsync(estudianteB, canal.Id, "Box B", franjaLunesASabado);

        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        var entradaPaciente = await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, franjaLunesASabado);

        await _factory.ConDbAsync(async db =>
        {
            var a = await db.EntradasCola.SingleAsync(e => e.Id == entradaA.Id);
            var b = await db.EntradasCola.SingleAsync(e => e.Id == entradaB.Id);
            var p = await db.EntradasCola.SingleAsync(e => e.Id == entradaPaciente.Id);

            Assert.Equal(EstadoEntradaCola.Esperando, a.Estado);
            Assert.Equal(EstadoEntradaCola.EnPropuesta, b.Estado);
            Assert.Equal(EstadoEntradaCola.EnPropuesta, p.Estado);

            var emp = await db.Emparejamientos.SingleAsync(em => em.EntradaEstudiante.CanalId == canal.Id);
            Assert.Equal(b.Id, emp.EntradaEstudianteId);
            Assert.Equal(p.Id, emp.EntradaPacienteId);
        });
    }

    // --- Anticipacion minima y horizonte -----------------------------------------------------

    [Fact]
    public async Task Nunca_propone_un_horario_con_menos_de_48h_de_anticipacion()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);

        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);

        var t0 = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);
        var reloj = new RelojFijo(t0);
        var opciones = new ColasOptions();
        var franjaAmplia = FranjasTodaLaSemana();

        // Franja bien amplia: sin el filtro de anticipacion minima, el primer candidato
        // "libre" caeria esta misma noche (bastante antes de las 48h).
        await CrearEntradaEstudianteDirectaAsync(canal.Id, estudiante.UsuarioId, t0, "Box", franjaAmplia);
        await CrearEntradaPacienteDirectaAsync(canal.Id, cliente.UsuarioId, paciente.Id, t0.AddSeconds(1), franjaAmplia);

        await _factory.ConDbAsync(db => EjecutarProcesadorAsync(reloj, opciones, canal.Id, db));

        var ventanaInicio = t0.AddHours(opciones.AnticipacionMinimaHoras);
        var ventanaFin = ventanaInicio.AddDays(opciones.HorizonteBusquedaDias);

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(em => em.EntradaEstudiante.CanalId == canal.Id);
            Assert.True(emp.FechaHoraPropuesta >= ventanaInicio,
                $"{emp.FechaHoraPropuesta:O} tendria que ser >= {ventanaInicio:O}");
            Assert.True(emp.FechaHoraPropuesta < ventanaFin,
                $"{emp.FechaHoraPropuesta:O} tendria que ser < {ventanaFin:O}");
        });
    }

    [Fact]
    public async Task Si_todos_los_candidatos_del_horizonte_estan_ocupados_la_entrada_sigue_esperando()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, duracionMinutos: 60);

        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);

        var t0 = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);
        var reloj = new RelojFijo(t0);
        var opciones = new ColasOptions();

        // Una sola franja semanal (60' exactos, igual a la duracion del canal): un unico
        // candidato posible por semana.
        var franjaLunes = ApiCliente.UnaFranja(DiaSemana.Lunes, new TimeOnly(10, 0), new TimeOnly(11, 0));

        var ventanaInicio = t0.AddHours(opciones.AnticipacionMinimaHoras);
        var primerLunes = PrimeraOcurrenciaDesde(ventanaInicio, DiaSemana.Lunes, new TimeOnly(10, 0));

        await CrearEntradaEstudianteDirectaAsync(canal.Id, estudiante.UsuarioId, t0, "Box", franjaLunes);
        await CrearEntradaPacienteDirectaAsync(canal.Id, cliente.UsuarioId, paciente.Id, t0.AddSeconds(1), franjaLunes);

        // Una ventana de 28 dias (horizonte por defecto) contiene exactamente 4 lunes: se
        // ocupan los 4 con otra practica del estudiante (fuera de colas).
        await _factory.ConDbAsync(async db =>
        {
            for (var i = 0; i < 4; i++)
            {
                db.PracticasClinicas.Add(new PracticaClinica
                {
                    EstudianteId = estudiante.UsuarioId,
                    MateriaId = materiaId,
                    FechaHoraInicio = primerLunes.AddDays(7 * i),
                    DuracionMinutos = 60,
                    Lugar = "Otra clínica",
                    TipoPacienteRequerido = TipoPaciente.Humano,
                    Estado = EstadoPracticaClinica.Publicada,
                    FechaCreacion = t0
                });
            }
            await db.SaveChangesAsync();
        });

        await _factory.ConDbAsync(db => EjecutarProcesadorAsync(reloj, opciones, canal.Id, db));

        await _factory.ConDbAsync(async db =>
        {
            Assert.False(await db.Emparejamientos.AnyAsync(em => em.EntradaEstudiante.CanalId == canal.Id));

            var e = await db.EntradasCola.SingleAsync(x => x.EstudianteId == estudiante.UsuarioId);
            var p = await db.EntradasCola.SingleAsync(x => x.PacienteId == paciente.Id);
            Assert.Equal(EstadoEntradaCola.Esperando, e.Estado);
            Assert.Equal(EstadoEntradaCola.Esperando, p.Estado);
        });
    }

    // --- No se solapa con otra practica ni con otro emparejamiento vivo ---------------------

    [Fact]
    public async Task No_se_propone_un_horario_que_choca_con_otra_practica_del_estudiante()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId, duracionMinutos: 60);

        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);

        var t0 = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);
        var reloj = new RelojFijo(t0);
        var opciones = new ColasOptions();

        var franjaLunes = ApiCliente.UnaFranja(DiaSemana.Lunes, new TimeOnly(10, 0), new TimeOnly(11, 0));

        var ventanaInicio = t0.AddHours(opciones.AnticipacionMinimaHoras);
        var primerLunes = PrimeraOcurrenciaDesde(ventanaInicio, DiaSemana.Lunes, new TimeOnly(10, 0));
        var segundoLunes = primerLunes.AddDays(7);

        await CrearEntradaEstudianteDirectaAsync(canal.Id, estudiante.UsuarioId, t0, "Box", franjaLunes);
        await CrearEntradaPacienteDirectaAsync(canal.Id, cliente.UsuarioId, paciente.Id, t0.AddSeconds(1), franjaLunes);

        // El estudiante ya tiene otra practica (del Banco normal, sin cola) justo en el
        // primer lunes disponible: el motor tiene que saltar al segundo.
        await _factory.ConDbAsync(async db =>
        {
            db.PracticasClinicas.Add(new PracticaClinica
            {
                EstudianteId = estudiante.UsuarioId,
                MateriaId = materiaId,
                FechaHoraInicio = primerLunes,
                DuracionMinutos = 60,
                Lugar = "Otra clínica",
                TipoPacienteRequerido = TipoPaciente.Humano,
                Estado = EstadoPracticaClinica.Publicada,
                FechaCreacion = t0
            });
            await db.SaveChangesAsync();
        });

        await _factory.ConDbAsync(db => EjecutarProcesadorAsync(reloj, opciones, canal.Id, db));

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(em => em.EntradaEstudiante.CanalId == canal.Id);
            Assert.Equal(segundoLunes, emp.FechaHoraPropuesta);
        });
    }

    [Fact]
    public async Task No_se_propone_un_horario_que_choca_con_otro_emparejamiento_vivo_del_estudiante_en_otro_canal()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canalA = await CrearCanalAsync(materiaId, duracionMinutos: 60);
        var canalB = await CrearCanalAsync(materiaId, duracionMinutos: 60);

        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);

        var clienteA = await _api.RegistrarClienteAsync();
        var pacienteA = await _api.CrearPacienteAsync(clienteA, TipoPaciente.Humano, "Paciente canal A");

        var clienteB = await _api.RegistrarClienteAsync();
        var pacienteB = await _api.CrearPacienteAsync(clienteB, TipoPaciente.Humano, "Paciente canal B");

        var t0 = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);
        var reloj = new RelojFijo(t0);
        var opciones = new ColasOptions();

        var franjaLunes = ApiCliente.UnaFranja(DiaSemana.Lunes, new TimeOnly(10, 0), new TimeOnly(11, 0));

        var ventanaInicio = t0.AddHours(opciones.AnticipacionMinimaHoras);
        var primerLunes = PrimeraOcurrenciaDesde(ventanaInicio, DiaSemana.Lunes, new TimeOnly(10, 0));
        var segundoLunes = primerLunes.AddDays(7);

        // El mismo estudiante ya tiene un emparejamiento vivo (PendienteAceptacion) en el
        // canal B, propuesto justo para el primer lunes disponible.
        var entradaEstB = await CrearEntradaEstudianteDirectaAsync(canalB.Id, estudiante.UsuarioId, t0, "Box B", franjaLunes);
        var entradaPacB = await CrearEntradaPacienteDirectaAsync(canalB.Id, clienteB.UsuarioId, pacienteB.Id, t0.AddSeconds(1), franjaLunes);

        await _factory.ConDbAsync(async db =>
        {
            db.Emparejamientos.Add(new Emparejamiento
            {
                EntradaEstudianteId = entradaEstB.Id,
                EntradaPacienteId = entradaPacB.Id,
                FechaPropuesta = t0,
                FechaHoraPropuesta = primerLunes,
                VenceAceptacionEn = t0.AddHours(24),
                Estado = EstadoEmparejamiento.PendienteAceptacion
            });

            var est = await db.EntradasCola.FindAsync(entradaEstB.Id);
            var pac = await db.EntradasCola.FindAsync(entradaPacB.Id);
            est!.Estado = EstadoEntradaCola.EnPropuesta;
            pac!.Estado = EstadoEntradaCola.EnPropuesta;

            await db.SaveChangesAsync();
        });

        // El mismo estudiante, de nuevo, en el canal A: tiene que saltar al segundo lunes.
        await CrearEntradaEstudianteDirectaAsync(canalA.Id, estudiante.UsuarioId, t0, "Box A", franjaLunes);
        await CrearEntradaPacienteDirectaAsync(canalA.Id, clienteA.UsuarioId, pacienteA.Id, t0.AddSeconds(1), franjaLunes);

        await _factory.ConDbAsync(db => EjecutarProcesadorAsync(reloj, opciones, canalA.Id, db));

        await _factory.ConDbAsync(async db =>
        {
            var empA = await db.Emparejamientos.SingleAsync(e => e.EntradaEstudiante.CanalId == canalA.Id);
            Assert.Equal(segundoLunes, empA.FechaHoraPropuesta);
        });
    }

    // --- Suspension y habilitacion, re-chequeadas al emparejar ------------------------------

    [Fact]
    public async Task Estudiante_suspendido_no_se_empareja_aunque_ya_estuviera_esperando()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var franjaAmplia = FranjasTodaLaSemana();

        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var entradaEstudiante = await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box", franjaAmplia);

        // Queda suspendido DESPUES de anotarse (p. ej. por un planton en otro emparejamiento):
        // tiene que re-chequearse al emparejar, no solo al anotarse.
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

        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        var entradaPaciente = await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, franjaAmplia);

        await _factory.ConDbAsync(async db =>
        {
            var e = await db.EntradasCola.SingleAsync(x => x.Id == entradaEstudiante.Id);
            var p = await db.EntradasCola.SingleAsync(x => x.Id == entradaPaciente.Id);

            Assert.Equal(EstadoEntradaCola.Esperando, e.Estado);
            Assert.Equal(EstadoEntradaCola.Esperando, p.Estado);
            Assert.False(await db.Emparejamientos.AnyAsync(em => em.EntradaEstudiante.CanalId == canal.Id));
        });
    }

    [Fact]
    public async Task Estudiante_sin_habilitacion_vigente_no_se_empareja()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var franjaAmplia = FranjasTodaLaSemana();

        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var entradaEstudiante = await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box", franjaAmplia);

        // Pierde la verificacion de su carrera DESPUES de anotarse: el motor tiene que
        // re-chequearla al emparejar (misma regla que "anotarse", via MateriaHabilitadaValidator).
        await _factory.ConDbAsync(async db =>
        {
            var vinculo = await db.EstudianteCarreras.SingleAsync(ec => ec.EstudianteId == estudiante.UsuarioId);
            vinculo.EstadoVerificacion = EstadoVerificacion.Rechazado;
            await db.SaveChangesAsync();
        });

        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        var entradaPaciente = await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, franjaAmplia);

        await _factory.ConDbAsync(async db =>
        {
            var e = await db.EntradasCola.SingleAsync(x => x.Id == entradaEstudiante.Id);
            var p = await db.EntradasCola.SingleAsync(x => x.Id == entradaPaciente.Id);

            Assert.Equal(EstadoEntradaCola.Esperando, e.Estado);
            Assert.Equal(EstadoEntradaCola.Esperando, p.Estado);
            Assert.False(await db.Emparejamientos.AnyAsync(em => em.EntradaEstudiante.CanalId == canal.Id));
        });
    }

    [Fact]
    public async Task Estudiante_no_se_empareja_con_un_paciente_de_su_propio_perfil()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var franjaAmplia = FranjasTodaLaSemana();

        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        // El mismo usuario activo como estudiante tiene tambien perfil de cliente (se activa
        // sobre un registro de ClienteParticular): puede cargar su propio paciente.
        var pacientePropio = await _api.CrearPacienteAsync(estudiante, TipoPaciente.Humano, "Paciente propio");

        var entradaEstudiante = await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box", franjaAmplia);
        var entradaPacientePropio = await _api.AnotarsePacienteOkAsync(estudiante, canal.Id, pacientePropio.Id, franjaAmplia);

        await _factory.ConDbAsync(async db =>
        {
            var e = await db.EntradasCola.SingleAsync(x => x.Id == entradaEstudiante.Id);
            var pPropio = await db.EntradasCola.SingleAsync(x => x.Id == entradaPacientePropio.Id);

            Assert.Equal(EstadoEntradaCola.Esperando, e.Estado);
            Assert.Equal(EstadoEntradaCola.Esperando, pPropio.Estado);
            Assert.False(await db.Emparejamientos.AnyAsync(em => em.EntradaEstudiante.CanalId == canal.Id));
        });

        // Un paciente ajeno si se empareja con el: el self-check no traba el resto del canal.
        var otroCliente = await _api.RegistrarClienteAsync();
        var otroPaciente = await _api.CrearPacienteAsync(otroCliente, TipoPaciente.Humano, "Paciente ajeno");
        var entradaOtroPaciente = await _api.AnotarsePacienteOkAsync(otroCliente, canal.Id, otroPaciente.Id, franjaAmplia);

        await _factory.ConDbAsync(async db =>
        {
            var e = await db.EntradasCola.SingleAsync(x => x.Id == entradaEstudiante.Id);
            var pPropio = await db.EntradasCola.SingleAsync(x => x.Id == entradaPacientePropio.Id);
            var pOtro = await db.EntradasCola.SingleAsync(x => x.Id == entradaOtroPaciente.Id);

            Assert.Equal(EstadoEntradaCola.EnPropuesta, e.Estado);
            Assert.Equal(EstadoEntradaCola.Esperando, pPropio.Estado);
            Assert.Equal(EstadoEntradaCola.EnPropuesta, pOtro.Estado);

            var emp = await db.Emparejamientos.SingleAsync(em => em.EntradaEstudiante.CanalId == canal.Id);
            Assert.Equal(pOtro.Id, emp.EntradaPacienteId);
        });
    }

    // --- Concurrencia real -------------------------------------------------------------------

    [Fact]
    public async Task N_anotaciones_simultaneas_terminan_sin_que_nadie_quede_en_dos_emparejamientos()
    {
        const int n = 4;
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var franjaAmplia = FranjasTodaLaSemana();

        for (var i = 0; i < n; i++)
        {
            var cliente = await _api.RegistrarClienteAsync();
            var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano, $"Paciente {i}");
            await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, franjaAmplia);
        }

        var estudiantes = new List<Actor>();
        for (var i = 0; i < n; i++)
            estudiantes.Add(await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5));

        var tareas = estudiantes
            .Select(est => _api.AnotarseEstudianteAsync(est, canal.Id, "Box concurrente", franjaAmplia))
            .ToArray();
        var respuestas = await Task.WhenAll(tareas);

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

        await _factory.ConDbAsync(async db =>
        {
            var entradas = await db.EntradasCola.Where(e => e.CanalId == canal.Id).ToListAsync();
            Assert.All(entradas, e => Assert.Equal(EstadoEntradaCola.EnPropuesta, e.Estado));

            var emparejamientos = await db.Emparejamientos
                .Where(e => e.EntradaEstudiante.CanalId == canal.Id)
                .ToListAsync();
            Assert.Equal(n, emparejamientos.Count);

            var idsEstudiante = emparejamientos.Select(e => e.EntradaEstudianteId).ToList();
            var idsPaciente = emparejamientos.Select(e => e.EntradaPacienteId).ToList();
            Assert.Equal(idsEstudiante.Count, idsEstudiante.Distinct().Count());
            Assert.Equal(idsPaciente.Count, idsPaciente.Distinct().Count());
        });
    }

    // --- Idempotencia --------------------------------------------------------------------

    [Fact]
    public async Task Correr_el_procedimiento_dos_veces_no_cambia_nada_la_segunda_vez()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var canal = await CrearCanalAsync(materiaId);
        var franjaAmplia = FranjasTodaLaSemana();

        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);

        // Un tercero que se queda esperando (sin pareja compatible del otro lado).
        var otroCliente = await _api.RegistrarClienteAsync();
        var otroPaciente = await _api.CrearPacienteAsync(otroCliente, TipoPaciente.Humano, "Paciente sin pareja");

        await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Box", franjaAmplia);
        await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, franjaAmplia);
        await _api.AnotarsePacienteOkAsync(otroCliente, canal.Id, otroPaciente.Id, franjaAmplia);

        var antes = await LeerEstadoDelCanalAsync(canal.Id);

        var reloj = new RelojFijo(DateTime.UtcNow);
        var opciones = new ColasOptions();
        await _factory.ConDbAsync(db => EjecutarProcesadorAsync(reloj, opciones, canal.Id, db));

        var despues = await LeerEstadoDelCanalAsync(canal.Id);

        Assert.Equal(antes.Entradas, despues.Entradas);
        Assert.Equal(antes.Emparejamientos, despues.Emparejamientos);
    }

    private async Task<(
        List<(int Id, EstadoEntradaCola Estado)> Entradas,
        List<(int EntradaEstudianteId, int EntradaPacienteId, EstadoEmparejamiento Estado, DateTime FechaHoraPropuesta)> Emparejamientos)>
        LeerEstadoDelCanalAsync(int canalId)
    {
        List<(int, EstadoEntradaCola)> entradas = null!;
        List<(int, int, EstadoEmparejamiento, DateTime)> emparejamientos = null!;

        await _factory.ConDbAsync(async db =>
        {
            entradas = await db.EntradasCola
                .Where(e => e.CanalId == canalId)
                .OrderBy(e => e.Id)
                .Select(e => new ValueTuple<int, EstadoEntradaCola>(e.Id, e.Estado))
                .ToListAsync();

            emparejamientos = await db.Emparejamientos
                .Where(e => e.EntradaEstudiante.CanalId == canalId)
                .OrderBy(e => e.Id)
                .Select(e => new ValueTuple<int, int, EstadoEmparejamiento, DateTime>(
                    e.EntradaEstudianteId, e.EntradaPacienteId, e.Estado, e.FechaHoraPropuesta))
                .ToListAsync();
        });

        return (entradas, emparejamientos);
    }
}
