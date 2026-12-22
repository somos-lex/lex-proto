using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Features.Diagnosticos;

// Resultado de la clase de diagnostico y derivacion a un tipo de clase (ODO-03). Apto deriva
// al paciente a la cola de un canal, todavia sin fecha (la asignacion es del sprint 2);
// NoApto no crea nada. No se guarda ningun dato clinico: solo el resultado y una observacion
// corta para el paciente.
public class DerivacionService : IDerivacionService
{
    private const string NoExisteInscripcion = "No existe la inscripción.";

    private readonly AppDbContext _db;
    private readonly IReloj _reloj;
    private readonly DiagnosticoOptions _opciones;

    public DerivacionService(AppDbContext db, IReloj reloj, IOptions<DiagnosticoOptions> opciones)
    {
        _db = db;
        _reloj = reloj;
        _opciones = opciones.Value;
    }

    // --- Registrar (o corregir) el resultado -------------------------------------------

    // Solo sobre una inscripcion Asistio. Se puede corregir mientras la derivacion siga EnCola:
    //   - Apto -> NoApto: la derivacion queda Cancelada (no se borra).
    //   - Apto -> Apto con otro canal: cambia el canal y conserva la fecha (no pierde el lugar).
    //   - NoApto -> Apto: si ya hubo una derivacion (cancelada), vuelve a la cola con fecha nueva.
    public async Task<ResultadoDiagnosticoResponse> RegistrarResultadoAsync(int inscripcionId, RegistrarResultadoRequest request)
    {
        var resultado = request.Resultado!.Value;
        var observacion = string.IsNullOrWhiteSpace(request.ObservacionPaciente) ? null : request.ObservacionPaciente.Trim();

        var claseId = await _db.InscripcionesDiagnostico
            .Where(i => i.Id == inscripcionId)
            .Select(i => (int?)i.ClaseDiagnosticoId)
            .FirstOrDefaultAsync()
            ?? throw new NotFoundException(NoExisteInscripcion);

        if (resultado == ResultadoDiagnostico.NoApto && request.CanalId is not null)
            throw new BadRequestException("Con un resultado NoApto no se elige tipo de clase: sacá el canal.");
        if (resultado == ResultadoDiagnostico.Apto && request.CanalId is null)
            throw new BadRequestException("Para un resultado Apto tenés que elegir el tipo de clase al que lo derivás (canalId).");

        await ResolutorDiagnostico.EnTransaccionConBloqueoAsync(_db, claseId, async () =>
        {
            var ahora = _reloj.AhoraUtc;
            var clase = await ResolutorDiagnostico.CargarConInscripcionesAsync(_db, claseId);
            ReglasDiagnostico.Resolver(clase, ahora, _opciones);
            var inscripcion = clase.Inscripciones.Single(i => i.Id == inscripcionId);

            if (inscripcion.Estado != EstadoInscripcionDiagnostico.Asistio)
                throw new BadRequestException("El resultado se registra solo si el paciente asistió a la clase.");

            var derivacion = await _db.DerivacionesPaciente.FirstOrDefaultAsync(d => d.InscripcionDiagnosticoId == inscripcionId);
            if (derivacion is not null && derivacion.Estado is EstadoDerivacion.Asignada or EstadoDerivacion.Realizada)
                throw new BadRequestException("La derivación ya tiene fecha asignada: el resultado ya no se puede corregir.");

            if (resultado == ResultadoDiagnostico.Apto)
            {
                var canal = await ValidarCanalAsync(request.CanalId!.Value, clase);
                if (derivacion is null)
                {
                    _db.DerivacionesPaciente.Add(new DerivacionPaciente
                    {
                        InscripcionDiagnosticoId = inscripcion.Id,
                        PacienteId = inscripcion.PacienteId,
                        ClienteId = inscripcion.ClienteId,
                        CanalId = canal.Id,
                        Estado = EstadoDerivacion.EnCola,
                        FechaDerivacion = ahora,
                        VenceEn = ahora.AddDays(_opciones.VigenciaDerivacionDias)
                    });
                }
                else
                {
                    if (derivacion.Estado == EstadoDerivacion.Cancelada)
                    {
                        // Habia salido de la cola (NoApto): vuelve al final, con fecha nueva.
                        derivacion.Estado = EstadoDerivacion.EnCola;
                        derivacion.FechaDerivacion = ahora;
                        derivacion.VenceEn = ahora.AddDays(_opciones.VigenciaDerivacionDias);
                    }
                    derivacion.CanalId = canal.Id;
                }
            }
            else if (derivacion is { Estado: EstadoDerivacion.EnCola })
            {
                derivacion.Estado = EstadoDerivacion.Cancelada;
            }

            inscripcion.Resultado = resultado;
            inscripcion.ObservacionPaciente = observacion;
            await _db.SaveChangesAsync();
        });

        var derivada = await _db.DerivacionesPaciente.AsNoTracking()
            .Where(d => d.InscripcionDiagnosticoId == inscripcionId && d.Estado != EstadoDerivacion.Cancelada)
            .Select(d => new DerivacionResumenResponse(d.Id, d.CanalId, d.Canal.Nombre, d.Estado))
            .FirstOrDefaultAsync();
        return new ResultadoDiagnosticoResponse(inscripcionId, resultado, derivada);
    }

    // --- Mis derivaciones (cliente) --------------------------------------------------------

    // Todas las del cliente, tambien las canceladas por una correccion, de la mas nueva a la
    // mas vieja.
    public async Task<IReadOnlyList<DerivacionResponse>> ListarMiasAsync(int clienteId) =>
        await _db.DerivacionesPaciente.AsNoTracking()
            .Where(d => d.ClienteId == clienteId)
            .OrderByDescending(d => d.FechaDerivacion).ThenByDescending(d => d.Id)
            .Select(d => new DerivacionResponse(
                d.Id, d.PacienteId, d.Paciente.NombreCompleto, d.CanalId, d.Canal.Nombre,
                d.Estado, d.FechaDerivacion, d.VenceEn))
            .ToListAsync();

    // --- Cola de un tipo de clase (facultad) -----------------------------------------------

    // Solo las EnCola, de la mas antigua a la mas nueva. El canal puede estar inactivo: su
    // cola sigue visible.
    public async Task<IReadOnlyList<DerivadoCanalResponse>> ListarDeCanalAsync(int canalId)
    {
        if (!await _db.CanalesPractica.AnyAsync(c => c.Id == canalId))
            throw new NotFoundException($"No existe el canal {canalId}.");

        return await _db.DerivacionesPaciente.AsNoTracking()
            .Where(d => d.CanalId == canalId && d.Estado == EstadoDerivacion.EnCola)
            .OrderBy(d => d.FechaDerivacion).ThenBy(d => d.Id)
            .Select(d => new DerivadoCanalResponse(
                d.Id, d.Paciente.NombreCompleto, d.Paciente.Dni, d.Cliente.Usuario.Telefono, d.FechaDerivacion))
            .ToListAsync();
    }

    // --- Internos ----------------------------------------------------------------------

    // El canal tiene que existir, estar activo, ser para personas y de la misma carrera que la
    // clase de diagnostico.
    private async Task<CanalPractica> ValidarCanalAsync(int canalId, ClaseDiagnostico clase)
    {
        var canal = await _db.CanalesPractica.AsNoTracking()
            .Include(c => c.Materia)
            .FirstOrDefaultAsync(c => c.Id == canalId)
            ?? throw new BadRequestException($"No existe el tipo de clase {canalId}.");

        if (!canal.Activo)
            throw new BadRequestException($"El tipo de clase '{canal.Nombre}' no está activo: elegí otro.");
        if (canal.TipoPaciente != TipoPaciente.Humano)
            throw new BadRequestException($"El tipo de clase '{canal.Nombre}' es para animales: elegí uno para personas.");
        if (canal.Materia.CarreraId != clase.CarreraId)
            throw new BadRequestException(
                $"El tipo de clase '{canal.Nombre}' es de otra carrera: elegí uno de {clase.Carrera.Nombre}.");

        return canal;
    }
}
