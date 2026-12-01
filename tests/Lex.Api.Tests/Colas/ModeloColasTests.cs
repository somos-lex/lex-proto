using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Tests.Infra;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Lex.Api.Tests.Colas;

// Ticket 01: todavia no hay service ni endpoints para las colas, asi que estas garantias se
// fijan escribiendo directo contra la base (ConDbAsync). El criterio es el mismo que en
// InscripcionPractica: la base impide el estado imposible, el service (tickets siguientes)
// solo da el mensaje.
[Collection(ApiCollection.Nombre)]
public class ModeloColasTests
{
    private readonly LexApiFactory _factory;
    private readonly ApiCliente _api;

    public ModeloColasTests(LexApiFactory factory)
    {
        _factory = factory;
        _api = new ApiCliente(factory);
    }

    private async Task<int> CrearCanalAsync()
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        var canal = new CanalPractica
        {
            MateriaId = materia.Id,
            Nombre = $"Canal de prueba {Guid.NewGuid():N}",
            TipoPaciente = TipoPaciente.Humano,
            DuracionMinutos = 60,
            Activo = true
        };

        await _factory.ConDbAsync(async db =>
        {
            db.CanalesPractica.Add(canal);
            await db.SaveChangesAsync();
        });

        return canal.Id;
    }

    private async Task<(Actor Estudiante, int CarreraId)> EstudianteVerificadoAsync()
    {
        var materia = await _api.MateriaAsync("Odontología", "Periodoncia");
        var estudiante = await _api.EstudianteVerificadoAsync(materia.CarreraId, anioCursado: 5);
        return (estudiante, materia.CarreraId);
    }

    private async Task<(Actor Cliente, int PacienteId)> ClienteConPacienteAsync()
    {
        var cliente = await _api.RegistrarClienteAsync();
        var paciente = await _api.CrearPacienteAsync(cliente, TipoPaciente.Humano);
        return (cliente, paciente.Id);
    }

    private static EntradaCola NuevaEntradaEstudiante(int canalId, int estudianteId) => new()
    {
        CanalId = canalId,
        Lado = LadoEntradaCola.Estudiante,
        EstudianteId = estudianteId,
        Estado = EstadoEntradaCola.Esperando,
        FechaIngreso = DateTime.UtcNow,
        VenceEn = DateTime.UtcNow.AddDays(45),
        Lugar = "Clínica de la Facultad, box 3"
    };

    private static EntradaCola NuevaEntradaPaciente(int canalId, int clienteId, int pacienteId) => new()
    {
        CanalId = canalId,
        Lado = LadoEntradaCola.Paciente,
        ClienteId = clienteId,
        PacienteId = pacienteId,
        Estado = EstadoEntradaCola.Esperando,
        FechaIngreso = DateTime.UtcNow,
        VenceEn = DateTime.UtcNow.AddDays(45),
        RequisitosAceptados = true,
        FechaAceptacionRequisitos = DateTime.UtcNow
    };

    // --- Una entrada activa por estudiante y canal ---------------------------------

    [Fact]
    public async Task Dos_entradas_activas_del_mismo_estudiante_en_un_canal_dan_23505()
    {
        var canalId = await CrearCanalAsync();
        var (estudiante, _) = await EstudianteVerificadoAsync();

        await _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(NuevaEntradaEstudiante(canalId, estudiante.UsuarioId));
            await db.SaveChangesAsync();
        });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(NuevaEntradaEstudiante(canalId, estudiante.UsuarioId));
            await db.SaveChangesAsync();
        }));

        Assert.True(ErroresPostgres.EsViolacionUnica(ex, "ux_entrada_cola_estudiante_activa"));
    }

    // --- Una entrada activa por paciente y canal ------------------------------------

    [Fact]
    public async Task Dos_entradas_activas_del_mismo_paciente_en_un_canal_dan_23505()
    {
        var canalId = await CrearCanalAsync();
        var (cliente, pacienteId) = await ClienteConPacienteAsync();

        await _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(NuevaEntradaPaciente(canalId, cliente.UsuarioId, pacienteId));
            await db.SaveChangesAsync();
        });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(NuevaEntradaPaciente(canalId, cliente.UsuarioId, pacienteId));
            await db.SaveChangesAsync();
        }));

        Assert.True(ErroresPostgres.EsViolacionUnica(ex, "ux_entrada_cola_paciente_activa"));
    }

    // --- Una entrada no esta en dos emparejamientos vivos ---------------------------

    [Fact]
    public async Task Una_entrada_en_dos_emparejamientos_vivos_da_23505()
    {
        var canalId = await CrearCanalAsync();
        var (estudiante, _) = await EstudianteVerificadoAsync();
        var (primerCliente, primerPacienteId) = await ClienteConPacienteAsync();
        var (segundoCliente, segundoPacienteId) = await ClienteConPacienteAsync();

        var entradaEstudiante = NuevaEntradaEstudiante(canalId, estudiante.UsuarioId);
        entradaEstudiante.Estado = EstadoEntradaCola.EnPropuesta;
        var primeraEntradaPaciente = NuevaEntradaPaciente(canalId, primerCliente.UsuarioId, primerPacienteId);
        primeraEntradaPaciente.Estado = EstadoEntradaCola.EnPropuesta;
        var segundaEntradaPaciente = NuevaEntradaPaciente(canalId, segundoCliente.UsuarioId, segundoPacienteId);
        segundaEntradaPaciente.Estado = EstadoEntradaCola.EnPropuesta;

        await _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.AddRange(entradaEstudiante, primeraEntradaPaciente, segundaEntradaPaciente);
            await db.SaveChangesAsync();

            db.Emparejamientos.Add(new Emparejamiento
            {
                EntradaEstudianteId = entradaEstudiante.Id,
                EntradaPacienteId = primeraEntradaPaciente.Id,
                FechaPropuesta = DateTime.UtcNow,
                FechaHoraPropuesta = DateTime.UtcNow.AddDays(10),
                VenceAceptacionEn = DateTime.UtcNow.AddHours(24),
                Estado = EstadoEmparejamiento.PendienteAceptacion
            });
            await db.SaveChangesAsync();
        });

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => _factory.ConDbAsync(async db =>
        {
            db.Emparejamientos.Add(new Emparejamiento
            {
                EntradaEstudianteId = entradaEstudiante.Id,
                EntradaPacienteId = segundaEntradaPaciente.Id,
                FechaPropuesta = DateTime.UtcNow,
                FechaHoraPropuesta = DateTime.UtcNow.AddDays(11),
                VenceAceptacionEn = DateTime.UtcNow.AddHours(24),
                Estado = EstadoEmparejamiento.PendienteAceptacion
            });
            await db.SaveChangesAsync();
        }));

        Assert.True(ErroresPostgres.EsViolacionUnica(ex, "ux_emparejamiento_entrada_estudiante_vivo"));
    }

    // --- CHECK: el lado coherente con los ids que estan llenos ----------------------

    [Fact]
    public async Task Una_fila_con_el_lado_incoherente_viola_el_CHECK()
    {
        var canalId = await CrearCanalAsync();
        var (cliente, _) = await ClienteConPacienteAsync();

        // Lado = Estudiante pero con cliente_id lleno y estudiante_id vacio: ninguna de las
        // dos mitades del CHECK se cumple.
        var entradaIncoherente = new EntradaCola
        {
            CanalId = canalId,
            Lado = LadoEntradaCola.Estudiante,
            EstudianteId = null,
            ClienteId = cliente.UsuarioId,
            PacienteId = null,
            Estado = EstadoEntradaCola.Esperando,
            FechaIngreso = DateTime.UtcNow,
            VenceEn = DateTime.UtcNow.AddDays(45)
        };

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(entradaIncoherente);
            await db.SaveChangesAsync();
        }));

        var pg = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal("23514", pg.SqlState); // check_violation
        Assert.Equal("ck_entrada_cola_lado", pg.ConstraintName);
    }

    // --- Las entradas canceladas no cuentan para los indices ------------------------

    [Fact]
    public async Task Entradas_canceladas_no_cuentan_para_los_indices()
    {
        var canalId = await CrearCanalAsync();
        var (estudiante, _) = await EstudianteVerificadoAsync();

        var primera = NuevaEntradaEstudiante(canalId, estudiante.UsuarioId);
        await _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(primera);
            await db.SaveChangesAsync();
        });

        // Cancelar la primera entrada la saca del indice parcial.
        await _factory.ConDbAsync(async db =>
        {
            var entrada = await db.EntradasCola.SingleAsync(e => e.Id == primera.Id);
            entrada.Estado = EstadoEntradaCola.Cancelada;
            await db.SaveChangesAsync();
        });

        // Una segunda entrada activa del mismo estudiante en el mismo canal ya no choca.
        await _factory.ConDbAsync(async db =>
        {
            db.EntradasCola.Add(NuevaEntradaEstudiante(canalId, estudiante.UsuarioId));
            await db.SaveChangesAsync();
        });

        await _factory.ConDbAsync(async db =>
        {
            var activas = await db.EntradasCola
                .Where(e => e.CanalId == canalId && e.EstudianteId == estudiante.UsuarioId
                    && e.Estado != EstadoEntradaCola.Cancelada)
                .CountAsync();
            Assert.Equal(1, activas);
        });
    }
}
