using System.Net;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas.Canales;
using Lex.Api.Features.Colas.Emparejamientos;
using Lex.Api.Features.Colas.Entradas;
using Lex.Api.Features.Pacientes;
using Lex.Api.Features.Practicas;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Tests.Practicas;

// Ticket 07: los tres puntos donde una practica nacida de una cola (EmparejamientoId no nulo)
// tiene que comportarse distinto del flujo actual de InscripcionService/PracticaService, mas
// los tests de no-regresion con una practica publicada a mano (sin EmparejamientoId), que no
// tienen que ver intervenir al modulo de colas para nada (README_PRACTICAS.md).
[Collection(ApiCollection.Nombre)]
public class IntegracionColasTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public IntegracionColasTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    // Toda la semana, bien amplia: cualquier par de entradas con esta franja encuentra
    // horario en comun sin importar que dia es "ahora" (mismo criterio que ProcesadorCanalTests
    // y EmparejamientoControllerTests).
    private static List<FranjaRequest> FranjasTodaLaSemana() =>
        Enum.GetValues<DiaSemana>()
            .Select(d => new FranjaRequest(d, new TimeOnly(0, 0), new TimeOnly(23, 30)))
            .ToList();

    private async Task<(int MateriaId, int CarreraId)> MateriaPeriodonciaAsync()
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        return (materia.Id, materia.CarreraId);
    }

    // Anota a un estudiante y a un paciente en un canal propio (franjas amplias: el motor los
    // empareja de inmediato) y hace aceptar a las dos partes, hasta Confirmado: la practica de
    // cola (Cubierta) y la inscripcion (Inscripta) ya existen, con EmparejamientoId seteado.
    // Ninguna de las dos partes reconfirma: eso lo decide cada test segun lo que ejercite.
    private async Task<(Actor Estudiante, Actor Cliente, PacienteResponse Paciente, int CanalId, int PracticaId, int EmparejamientoId)>
        PracticaDeColaConfirmadaAsync()
    {
        var (materiaId, carreraId) = await MateriaPeriodonciaAsync();
        var admin = await _api.AdminAsync();
        var canal = await _api.CrearCanalOkAsync(
            admin, materiaId, $"Canal {Guid.NewGuid():N}", TipoPaciente.Humano, duracionMinutos: 60);

        var estudiante = await _api.EstudianteVerificadoAsync(carreraId, anioCursado: 5);
        await _api.AnotarseEstudianteOkAsync(estudiante, canal.Id, "Clínica de la Facultad, box 1", FranjasTodaLaSemana());

        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        await _api.AnotarsePacienteOkAsync(cliente, canal.Id, paciente.Id, FranjasTodaLaSemana());

        var propuesta = Assert.Single(await _api.ListarEmparejamientosMiosAsync(estudiante));
        await _api.AceptarEmparejamientoOkAsync(estudiante, propuesta.Id);
        var confirmado = await _api.AceptarEmparejamientoOkAsync(cliente, propuesta.Id);

        return (estudiante, cliente, paciente, canal.Id, confirmado.PracticaClinicaId!.Value, propuesta.Id);
    }

    // Anonimo no sirve aca: una practica Cubierta no es Publicada, y el detalle publico
    // (sin token) responde 404 para cualquiera que no sea parte (PracticaService.ObtenerAsync).
    private async Task<int> InscripcionVigenteIdAsync(int practicaId, string tokenDeParte)
    {
        var detalle = await ApiCliente.LeerAsync<PracticaDetalleResponse>(
            await _api.GetAsync($"/api/practicas/{practicaId}", tokenDeParte));
        return detalle.Inscripcion!.Id;
    }

    // --- Punto 1: cancelar una inscripcion de una practica de cola ------------------------

    // Antes de reconfirmar: el cliente (dueño del paciente) cancela la inscripcion. Cae el
    // emparejamiento (CanceladoAnticipado: pierde el lugar, SIN planton), el estudiante vuelve
    // a la cola con su lugar, y la practica/inscripcion quedan Canceladas -NUNCA Publicada,
    // porque nadie la publico: nacio de la cola (confirmaciones-sanciones, api-frontend).
    [Fact]
    public async Task Cancelar_inscripcion_de_una_practica_de_cola_delega_en_el_emparejamiento_y_no_vuelve_a_publicada()
    {
        var (estudiante, cliente, _, canalId, practicaId, idEmparejamiento) = await PracticaDeColaConfirmadaAsync();
        var inscripcionId = await InscripcionVigenteIdAsync(practicaId, cliente.Token);

        var cancelada = await ApiCliente.LeerAsync<InscripcionResponse>(
            await _api.PostAsync($"/api/inscripciones/{inscripcionId}/cancelar", cliente.Token, new { motivo = "No puedo ir." }));

        Assert.Equal(EstadoInscripcionPractica.Cancelada, cancelada.Estado);
        // Nunca vuelve a Publicada: a diferencia del flujo actual, esta practica nacio de la
        // cola (confirmaciones-sanciones: "Nunca vuelve a Publicada").
        Assert.Equal(EstadoPracticaClinica.Cancelada, cancelada.Practica.Estado);

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == idEmparejamiento);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.CanceladoAnticipado, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Paciente, emp.ParteResponsable);

            // Quien cancelo (el cliente/paciente) pierde el lugar; el estudiante, que cumplio,
            // vuelve a la cola con su FechaIngreso original.
            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaPaciente.Estado);
            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Esperando, entradaEstudiante.Estado);

            // Cancelar antes de reconfirmar: pierde el lugar, pero SIN planton.
            Assert.Empty(await db.Plantones.Where(p => p.CanalId == canalId).ToListAsync());
        });
    }

    // --- Punto 2: cancelar una practica de cola (siempre el estudiante) -------------------

    // El estudiante cancela su propia practica de cola, antes de reconfirmar: delega igual
    // que la inscripcion, y cuenta como cancelacion del estudiante (CanceladoAnticipado: sin
    // planton porque todavia no reconfirmo). El cliente/paciente vuelve a la cola.
    [Fact]
    public async Task Cancelar_una_practica_de_cola_delega_en_el_emparejamiento_y_el_paciente_vuelve_a_la_cola()
    {
        var (estudiante, cliente, _, canalId, practicaId, idEmparejamiento) = await PracticaDeColaConfirmadaAsync();

        var cancelada = await ApiCliente.LeerAsync<PracticaDetalleResponse>(
            await _api.PostAsync($"/api/practicas/{practicaId}/cancelar", estudiante.Token, new { motivo = "Me enfermé." }));

        Assert.Equal(EstadoPracticaClinica.Cancelada, cancelada.Practica.Estado);

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == idEmparejamiento);
            Assert.Equal(EstadoEmparejamiento.Caido, emp.Estado);
            Assert.Equal(MotivoCaidaEmparejamiento.CanceladoAnticipado, emp.MotivoCaida);
            Assert.Equal(ParteResponsableCaida.Estudiante, emp.ParteResponsable);

            var entradaEstudiante = await db.EntradasCola.SingleAsync(e => e.EstudianteId == estudiante.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Cancelada, entradaEstudiante.Estado);
            var entradaPaciente = await db.EntradasCola.SingleAsync(e => e.ClienteId == cliente.UsuarioId);
            Assert.Equal(EstadoEntradaCola.Esperando, entradaPaciente.Estado);

            var inscripcion = await db.InscripcionesPractica.SingleAsync(i => i.PracticaClinicaId == practicaId);
            Assert.Equal(EstadoInscripcionPractica.Cancelada, inscripcion.Estado);

            Assert.Empty(await db.Plantones.Where(p => p.CanalId == canalId).ToListAsync());
        });
    }

    // --- Punto 3: registrar asistencia (NoAsistio) de una practica de cola ----------------

    // NoAsistio en una practica de cola es, ademas de la constancia de siempre, un planton
    // del paciente (confirmaciones-sanciones) y cierra el Emparejamiento (Realizado).
    [Fact]
    public async Task NoAsistio_en_una_practica_de_cola_registra_planton_del_paciente_y_cierra_el_emparejamiento()
    {
        var (estudiante, cliente, _, canalId, practicaId, idEmparejamiento) = await PracticaDeColaConfirmadaAsync();

        // La asistencia solo se registra desde FechaHoraInicio: el motor nunca propone un
        // turno a menos de 48 h, asi que hay que adelantar el reloj de la practica a mano,
        // igual que ConstanciaTests.
        await _factory.ConDbAsync(db => db.PracticasClinicas
            .Where(p => p.Id == practicaId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.FechaHoraInicio, DateTime.UtcNow.AddMinutes(-10))));

        var constancia = await ApiCliente.LeerAsync<ConstanciaResponse>(
            await _api.RegistrarAsistenciaAsync(estudiante, practicaId, asistio: false));

        Assert.False(constancia.AsistenciaRegistrada);

        await _factory.ConDbAsync(async db =>
        {
            var practica = await db.PracticasClinicas.SingleAsync(p => p.Id == practicaId);
            Assert.Equal(EstadoPracticaClinica.Realizada, practica.Estado);

            var inscripcion = await db.InscripcionesPractica.SingleAsync(i => i.PracticaClinicaId == practicaId);
            Assert.Equal(EstadoInscripcionPractica.NoAsistio, inscripcion.Estado);

            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == idEmparejamiento);
            Assert.Equal(EstadoEmparejamiento.Realizado, emp.Estado);

            var planton = await db.Plantones.SingleAsync(p => p.CanalId == canalId);
            Assert.Equal(cliente.UsuarioId, planton.UsuarioId);
            Assert.Equal(MotivoPlanton.NoAsistio, planton.Motivo);
        });
    }

    // El mismo camino, pero Asistio: el Emparejamiento igual cierra a Realizado (si solo
    // cerrara en NoAsistio, uno Asistio quedaria Confirmado para siempre y expondria al canal
    // al bug de ProcesadorCanal que se corrigio en este mismo ticket). Sin planton.
    [Fact]
    public async Task Asistio_en_una_practica_de_cola_cierra_el_emparejamiento_sin_planton()
    {
        var (estudiante, _, _, canalId, practicaId, idEmparejamiento) = await PracticaDeColaConfirmadaAsync();

        await _factory.ConDbAsync(db => db.PracticasClinicas
            .Where(p => p.Id == practicaId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.FechaHoraInicio, DateTime.UtcNow.AddMinutes(-10))));

        await ApiCliente.AssertStatusAsync(
            await _api.RegistrarAsistenciaAsync(estudiante, practicaId, asistio: true), HttpStatusCode.OK);

        await _factory.ConDbAsync(async db =>
        {
            var emp = await db.Emparejamientos.SingleAsync(e => e.Id == idEmparejamiento);
            Assert.Equal(EstadoEmparejamiento.Realizado, emp.Estado);

            Assert.Empty(await db.Plantones.Where(p => p.CanalId == canalId).ToListAsync());
        });
    }

    // --- No regresion: practica publicada a mano (sin EmparejamientoId) -------------------

    private async Task<(Actor Estudiante, PracticaDetalleResponse Practica)> PracticaPublicadaAMano()
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        var estudiante = await _api.EstudianteVerificadoAsync(materia.CarreraId, anioCursado: 5);
        return (estudiante, await _api.PublicarOkAsync(estudiante, materia.Id, TipoPaciente.Humano));
    }

    // El cambio de PracticaService.CancelarAsync esta condicionado a EmparejamientoId: una
    // practica publicada a mano sigue arrastrando la inscripcion vigente a Cancelada (lo que
    // ya hacia antes de este ticket), sin que el modulo de colas intervenga para nada. No
    // existia un test dedicado a este camino (el analogo para InscripcionService.CancelarAsync
    // ya esta cubierto por InscripcionTests.Cancelar_la_inscripcion_devuelve_la_practica_a_publicada_y_libera_el_cupo).
    [Fact]
    public async Task Cancelar_una_practica_publicada_a_mano_arrastra_la_inscripcion_sin_tocar_colas()
    {
        var (estudiante, practica) = await PracticaPublicadaAMano();
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        var inscripcion = await ApiCliente.LeerAsync<InscripcionResponse>(
            await _api.InscribirAsync(cliente, practica.Practica.Id, paciente.Id), HttpStatusCode.Created);

        var cancelada = await ApiCliente.LeerAsync<PracticaDetalleResponse>(
            await _api.PostAsync($"/api/practicas/{practica.Practica.Id}/cancelar", estudiante.Token, new { motivo = "Se suspendio la catedra." }));

        Assert.Equal(EstadoPracticaClinica.Cancelada, cancelada.Practica.Estado);

        await _factory.ConDbAsync(async db =>
        {
            var inscripcionCancelada = await db.InscripcionesPractica.SingleAsync(i => i.Id == inscripcion.Id);
            Assert.Equal(EstadoInscripcionPractica.Cancelada, inscripcionCancelada.Estado);
            Assert.NotNull(inscripcionCancelada.MotivoCancelacion);

            // Sin EmparejamientoId: nunca se creo un Emparejamiento para esta practica (el
            // modulo de colas no tiene por que intervenir en este camino).
            Assert.Equal(0, await db.Emparejamientos.CountAsync(e => e.PracticaClinicaId == practica.Practica.Id));
        });
    }

    // Idem para NoAsistio: sin EmparejamientoId no hay planton ni Emparejamiento que tocar.
    // ConstanciaTests ya prueba la emision de la constancia en este camino; esto agrega la
    // garantia de que las colas no intervienen.
    [Fact]
    public async Task NoAsistio_en_una_practica_publicada_a_mano_no_registra_planton_ni_toca_colas()
    {
        var materia = await _api.MateriaAsync("Odontología", "Clínica Integral Adulto");
        var estudiante = await _api.EstudianteVerificadoAsync(materia.CarreraId, anioCursado: 5);
        var practica = await _api.PublicarOkAsync(estudiante, materia.Id, TipoPaciente.Humano);
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        await ApiCliente.AssertStatusAsync(
            await _api.InscribirAsync(cliente, practica.Practica.Id, paciente.Id), HttpStatusCode.Created);

        var id = practica.Practica.Id;
        await _factory.ConDbAsync(db => db.PracticasClinicas
            .Where(p => p.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.FechaHoraInicio, DateTime.UtcNow.AddMinutes(-10))));

        var constancia = await ApiCliente.LeerAsync<ConstanciaResponse>(
            await _api.RegistrarAsistenciaAsync(estudiante, id, asistio: false));

        Assert.False(constancia.AsistenciaRegistrada);

        // Sin EmparejamientoId: nunca se creo un Emparejamiento para esta practica, asi que no
        // hay a quien registrarle un planton por esta inasistencia.
        await _factory.ConDbAsync(async db =>
            Assert.Equal(0, await db.Emparejamientos.CountAsync(e => e.PracticaClinicaId == id)));
    }
}
