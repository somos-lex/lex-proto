using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas;
using Lex.Api.Features.Colas.Sanciones;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Lex.Api.Tests.Colas;

[Collection(ApiCollection.Nombre)]
public class SancionesColasTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public SancionesColasTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private sealed class RelojFijo : IReloj
    {
        public RelojFijo(DateTime inicioUtc)
        {
            AhoraUtc = DateTime.SpecifyKind(inicioUtc, DateTimeKind.Utc);
        }

        public DateTime AhoraUtc { get; set; }

        public void Avanzar(TimeSpan delta) => AhoraUtc = AhoraUtc.Add(delta);
    }

    private async Task<CanalPractica> CrearCanalAsync(string? nombre = null)
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        var canal = new CanalPractica
        {
            MateriaId = materia.Id,
            Nombre = nombre ?? $"Canal sanciones {Guid.NewGuid():N}",
            TipoPaciente = TipoPaciente.Humano,
            DuracionMinutos = 60,
            Activo = true
        };

        await _factory.ConDbAsync(async db =>
        {
            db.CanalesPractica.Add(canal);
            await db.SaveChangesAsync();
        });

        return canal;
    }

    private async Task<(Actor Estudiante, Actor Cliente, int EmparejamientoId)> CrearEscenarioEmparejamientoAsync(
        int canalId, DateTime referenciaUtc)
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        var estudiante = await _api.EstudianteVerificadoAsync(materia.CarreraId, anioCursado: 5);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);

        var emparejamientoId = await CrearEmparejamientoCaidoAsync(
            canalId, estudiante.UsuarioId, cliente.UsuarioId, paciente.Id, referenciaUtc);

        return (estudiante, cliente, emparejamientoId);
    }

    private async Task<int> CrearEmparejamientoCaidoAsync(
        int canalId, int estudianteId, int clienteId, int pacienteId, DateTime referenciaUtc)
    {
        var utc = DateTime.SpecifyKind(referenciaUtc, DateTimeKind.Utc);
        var entradaEst = new EntradaCola
        {
            CanalId = canalId,
            Lado = LadoEntradaCola.Estudiante,
            EstudianteId = estudianteId,
            Estado = EstadoEntradaCola.Cancelada,
            FechaIngreso = utc,
            VenceEn = utc.AddDays(45),
            Lugar = "Clínica de la Facultad, box 2"
        };
        var entradaPac = new EntradaCola
        {
            CanalId = canalId,
            Lado = LadoEntradaCola.Paciente,
            ClienteId = clienteId,
            PacienteId = pacienteId,
            Estado = EstadoEntradaCola.Cancelada,
            FechaIngreso = utc,
            VenceEn = utc.AddDays(45),
            RequisitosAceptados = true,
            FechaAceptacionRequisitos = utc
        };

        var emp = new Emparejamiento
        {
            EntradaEstudiante = entradaEst,
            EntradaPaciente = entradaPac,
            FechaPropuesta = utc,
            FechaHoraPropuesta = utc.AddDays(5),
            VenceAceptacionEn = utc.AddHours(24),
            Estado = EstadoEmparejamiento.Caido,
            MotivoCaida = MotivoCaidaEmparejamiento.NoAceptado,
            ParteResponsable = ParteResponsableCaida.Estudiante
        };

        await _factory.ConDbAsync(async db =>
        {
            db.Emparejamientos.Add(emp);
            await db.SaveChangesAsync();
        });

        return emp.Id;
    }

    private async Task<T> ConServicioAsync<T>(
        RelojFijo reloj,
        ColasOptions opciones,
        Func<IPlantonService, AppDbContext, Task<T>> accion)
    {
        T resultado = default!;
        await _factory.ConDbAsync(async db =>
        {
            var servicio = new PlantonService(db, reloj, Options.Create(opciones));
            resultado = await accion(servicio, db);
        });
        return resultado;
    }

    private Task ConServicioAsync(
        RelojFijo reloj,
        ColasOptions opciones,
        Func<IPlantonService, AppDbContext, Task> accion) =>
        ConServicioAsync<bool>(reloj, opciones, async (s, db) =>
        {
            await accion(s, db);
            return true;
        });

    private static ColasOptions OpcionesSancionesActivas() => new() { SancionesActivas = true };

    // --- Interruptor apagado por defecto (vía DI real de Program.cs) ----------------

    [Fact]
    public async Task Con_interruptor_apagado_5_plantones_quedan_registrados_y_no_generan_suspension()
    {
        var canal = await CrearCanalAsync();
        var (estudiante, _, emparejamientoId) = await CrearEscenarioEmparejamientoAsync(canal.Id, DateTime.UtcNow);

        using (var scope = _factory.Services.CreateScope())
        {
            var opciones = scope.ServiceProvider.GetRequiredService<IOptions<ColasOptions>>().Value;
            Assert.False(opciones.SancionesActivas);

            var plantones = scope.ServiceProvider.GetRequiredService<IPlantonService>();
            for (var i = 0; i < 5; i++)
            {
                var suspension = await plantones.RegistrarAsync(
                    estudiante.UsuarioId, canal.Id, MotivoPlanton.NoAceptoPropuesta, emparejamientoId);
                Assert.Null(suspension);
            }

            Assert.Null(await plantones.EstaSuspendidoAsync(estudiante.UsuarioId, canal.Id));
        }

        await _factory.ConDbAsync(async db =>
        {
            var cantidadPlantones = await db.Plantones
                .CountAsync(p => p.UsuarioId == estudiante.UsuarioId && p.CanalId == canal.Id);
            var cantidadSuspensiones = await db.SuspensionesCanal
                .CountAsync(s => s.UsuarioId == estudiante.UsuarioId && s.CanalId == canal.Id);

            Assert.Equal(5, cantidadPlantones);
            Assert.Equal(0, cantidadSuspensiones);
        });
    }

    // --- Interruptor prendido: el tercero suspende por 30 dias ----------------------

    [Fact]
    public async Task Con_interruptor_prendido_el_tercer_planton_suspende_por_30_dias_con_mensaje_claro()
    {
        var t0 = new DateTime(2026, 6, 1, 15, 0, 0, DateTimeKind.Utc);
        var reloj = new RelojFijo(t0);
        var opciones = OpcionesSancionesActivas();

        var canal = await CrearCanalAsync("Extracción de muela");
        var (estudiante, _, emparejamientoId) = await CrearEscenarioEmparejamientoAsync(canal.Id, t0);

        for (var i = 1; i <= 2; i++)
        {
            reloj.Avanzar(TimeSpan.FromHours(1));
            var susp = await ConServicioAsync(reloj, opciones, (s, _) =>
                s.RegistrarAsync(estudiante.UsuarioId, canal.Id, MotivoPlanton.NoAceptoPropuesta, emparejamientoId));
            Assert.Null(susp);

            var vigente = await ConServicioAsync(reloj, opciones, (s, _) =>
                s.EstaSuspendidoAsync(estudiante.UsuarioId, canal.Id));
            Assert.Null(vigente);
        }

        reloj.Avanzar(TimeSpan.FromHours(1));
        var momentoTercero = reloj.AhoraUtc;
        var suspensionCreada = await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(estudiante.UsuarioId, canal.Id, MotivoPlanton.NoReconfirmo, emparejamientoId));

        Assert.NotNull(suspensionCreada);
        Assert.Equal(canal.Id, suspensionCreada!.CanalId);
        Assert.Equal(canal.Nombre, suspensionCreada.CanalNombre);
        Assert.Equal(momentoTercero.AddDays(30), suspensionCreada.Hasta);
        Assert.Contains(canal.Nombre, suspensionCreada.Mensaje);
        Assert.Contains(HorarioArgentina.Describir(suspensionCreada.Hasta), suspensionCreada.Mensaje);

        var consultada = await ConServicioAsync(reloj, opciones, (s, _) =>
            s.EstaSuspendidoAsync(estudiante.UsuarioId, canal.Id));
        Assert.NotNull(consultada);
        Assert.Equal(suspensionCreada.Hasta, consultada!.Hasta);
        Assert.Equal(suspensionCreada.Mensaje, consultada.Mensaje);
    }

    // --- Otros canales no cuentan ---------------------------------------------------

    [Fact]
    public async Task Plantones_de_otro_canal_no_cuentan_ni_bloquean_otro_canal()
    {
        var t0 = new DateTime(2026, 6, 1, 15, 0, 0, DateTimeKind.Utc);
        var reloj = new RelojFijo(t0);
        var opciones = OpcionesSancionesActivas();

        var canalA = await CrearCanalAsync();
        var canalB = await CrearCanalAsync();
        var (estudiante, _, empA) = await CrearEscenarioEmparejamientoAsync(canalA.Id, t0);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        var empB = await CrearEmparejamientoCaidoAsync(canalB.Id, estudiante.UsuarioId, cliente.UsuarioId, paciente.Id, t0);

        // 2 en A + 2 en B = ninguno suspende todavia.
        for (var i = 0; i < 2; i++)
        {
            reloj.Avanzar(TimeSpan.FromHours(1));
            Assert.Null(await ConServicioAsync(reloj, opciones, (s, _) =>
                s.RegistrarAsync(estudiante.UsuarioId, canalA.Id, MotivoPlanton.NoAceptoPropuesta, empA)));
            Assert.Null(await ConServicioAsync(reloj, opciones, (s, _) =>
                s.RegistrarAsync(estudiante.UsuarioId, canalB.Id, MotivoPlanton.NoAceptoPropuesta, empB)));
        }

        // 3ro en A suspende solo en A; B sigue libre.
        reloj.Avanzar(TimeSpan.FromHours(1));
        var suspA = await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(estudiante.UsuarioId, canalA.Id, MotivoPlanton.CancelacionTardia, empA));

        Assert.NotNull(suspA);
        Assert.NotNull(await ConServicioAsync(reloj, opciones, (s, _) =>
            s.EstaSuspendidoAsync(estudiante.UsuarioId, canalA.Id)));
        Assert.Null(await ConServicioAsync(reloj, opciones, (s, _) =>
            s.EstaSuspendidoAsync(estudiante.UsuarioId, canalB.Id)));
    }

    // --- Plantones de hace mas de 90 dias no cuentan --------------------------------

    [Fact]
    public async Task Plantones_de_hace_mas_de_90_dias_no_cuentan()
    {
        var t0 = new DateTime(2026, 1, 1, 15, 0, 0, DateTimeKind.Utc);
        var reloj = new RelojFijo(t0);
        var opciones = OpcionesSancionesActivas();

        var canal = await CrearCanalAsync();
        var (estudiante, _, empId) = await CrearEscenarioEmparejamientoAsync(canal.Id, t0);

        // 1ro en dia 0
        await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(estudiante.UsuarioId, canal.Id, MotivoPlanton.NoAceptoPropuesta, empId));

        // 2do en dia 10
        reloj.AhoraUtc = t0.AddDays(10);
        await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(estudiante.UsuarioId, canal.Id, MotivoPlanton.NoAceptoPropuesta, empId));

        // 3ro en dia 91: el del dia 0 tiene 91 dias (> 90), no cuenta -> quedan 2 en ventana.
        reloj.AhoraUtc = t0.AddDays(91);
        var tercero = await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(estudiante.UsuarioId, canal.Id, MotivoPlanton.NoReconfirmo, empId));
        Assert.Null(tercero);
        Assert.Null(await ConServicioAsync(reloj, opciones, (s, _) =>
            s.EstaSuspendidoAsync(estudiante.UsuarioId, canal.Id)));

        // 4to en dia 92: el del dia 10 (82 dias) + dia 91 + dia 92 = 3 -> suspende.
        reloj.AhoraUtc = t0.AddDays(92);
        var cuarto = await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(estudiante.UsuarioId, canal.Id, MotivoPlanton.CancelacionTardia, empId));
        Assert.NotNull(cuarto);
    }

    // --- Tras una suspension el conteo arranca de cero y vence a los 30 dias --------

    [Fact]
    public async Task Tras_una_suspension_el_conteo_arranca_de_cero_y_vence_a_los_30_dias()
    {
        var t0 = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        var reloj = new RelojFijo(t0);
        var opciones = OpcionesSancionesActivas();

        var canal = await CrearCanalAsync();
        var (_, cliente, empId) = await CrearEscenarioEmparejamientoAsync(canal.Id, t0);

        // Aplica tambien al usuario_id del cliente duenio del paciente.
        await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(cliente.UsuarioId, canal.Id, MotivoPlanton.NoAsistio, empId));
        reloj.Avanzar(TimeSpan.FromHours(1));
        await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(cliente.UsuarioId, canal.Id, MotivoPlanton.NoAceptoPropuesta, empId));
        reloj.Avanzar(TimeSpan.FromHours(1));
        var primeraSuspension = await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(cliente.UsuarioId, canal.Id, MotivoPlanton.NoReconfirmo, empId));

        Assert.NotNull(primeraSuspension);
        var finPrimera = primeraSuspension!.Hasta;

        // Un segundo antes de los 30 dias sigue suspendido.
        reloj.AhoraUtc = finPrimera.AddSeconds(-1);
        Assert.NotNull(await ConServicioAsync(reloj, opciones, (s, _) =>
            s.EstaSuspendidoAsync(cliente.UsuarioId, canal.Id)));

        // Exactamente a los 30 dias vence (Hasta > ahora ya es false).
        reloj.AhoraUtc = finPrimera;
        Assert.Null(await ConServicioAsync(reloj, opciones, (s, _) =>
            s.EstaSuspendidoAsync(cliente.UsuarioId, canal.Id)));

        // Aun dentro de los 90 dias de los primeros plantones, el conteo arranco de cero:
        // los dos nuevos no suspenden; recien el tercero posterior vuelve a suspender.
        reloj.AhoraUtc = finPrimera.AddDays(1);
        Assert.Null(await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(cliente.UsuarioId, canal.Id, MotivoPlanton.NoAsistio, empId)));

        reloj.Avanzar(TimeSpan.FromDays(1));
        Assert.Null(await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(cliente.UsuarioId, canal.Id, MotivoPlanton.NoAceptoPropuesta, empId)));
        Assert.Null(await ConServicioAsync(reloj, opciones, (s, _) =>
            s.EstaSuspendidoAsync(cliente.UsuarioId, canal.Id)));

        reloj.Avanzar(TimeSpan.FromDays(1));
        var segundaSuspension = await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(cliente.UsuarioId, canal.Id, MotivoPlanton.NoAsistio, empId));
        Assert.NotNull(segundaSuspension);
        Assert.Equal(reloj.AhoraUtc.AddDays(30), segundaSuspension!.Hasta);
    }

    // --- Plazos y cantidades vienen de ColasOptions ---------------------------------

    [Fact]
    public async Task Respeta_umbrales_y_plazos_configurados_en_ColasOptions()
    {
        var t0 = new DateTime(2026, 6, 1, 15, 0, 0, DateTimeKind.Utc);
        var reloj = new RelojFijo(t0);
        var opciones = new ColasOptions
        {
            SancionesActivas = true,
            PlantonesParaSuspender = 2,
            VentanaPlantonesDias = 10,
            DuracionSuspensionDias = 7
        };

        var canal = await CrearCanalAsync();
        var (estudiante, _, empId) = await CrearEscenarioEmparejamientoAsync(canal.Id, t0);

        // Dia 0: 1er planton
        await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(estudiante.UsuarioId, canal.Id, MotivoPlanton.NoAceptoPropuesta, empId));

        // Dia 11: fuera de la ventana de 10 dias, no suspende al 2do
        reloj.AhoraUtc = t0.AddDays(11);
        Assert.Null(await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(estudiante.UsuarioId, canal.Id, MotivoPlanton.NoAceptoPropuesta, empId)));

        // Dia 12: 2do dentro de la ventana de 10 dias -> suspende por 7 dias
        reloj.AhoraUtc = t0.AddDays(12);
        var suspension = await ConServicioAsync(reloj, opciones, (s, _) =>
            s.RegistrarAsync(estudiante.UsuarioId, canal.Id, MotivoPlanton.NoReconfirmo, empId));

        Assert.NotNull(suspension);
        Assert.Equal(t0.AddDays(12 + 7), suspension!.Hasta);
    }
}
