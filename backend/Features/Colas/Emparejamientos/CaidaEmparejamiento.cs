using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas.Sanciones;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Features.Colas.Emparejamientos;

// Logica comun de una caida de Emparejamiento: rechazo explicito, vencimiento de la propuesta
// o de la reconfirmacion (ticket 06, dentro de ProcesadorCanal), o una cancelacion futura
// (ticket 07). Deja el Emparejamiento en Caido, decide quien sale de la cola (Cancelada) y
// quien vuelve a Esperando con su FechaIngreso original (no se toca), cancela la
// PracticaClinica/InscripcionPractica si ya existian (nunca vuelven a Publicada/Inscripta) y
// registra el planton de quien corresponda (ticket 03), salvo un rechazo explicito (no es
// planton: ver confirmaciones-sanciones).
//
// Estatica y SIN SaveChanges propio, a proposito: la llama tanto EmparejamientoService (que
// hace el unico SaveChanges de su operacion) como ProcesadorCanal (Motor), que por contrato
// nunca guarda por su cuenta (ver el comentario grande en Motor/ProcesadorCanal.cs). Por eso
// usa IPlantonService.RegistrarSinGuardarAsync y no RegistrarAsync: ese ultimo hace su propio
// SaveChanges, y llamarlo desde dentro de ProcesadorCanal volveria a abrir el problema que esa
// clase documenta evitar (una violacion unica de otra operacion que toco el mismo canal
// escaparia sin traducir, antes de que el try/catch del llamador llegue a ejecutarse).
public static class CaidaEmparejamiento
{
    // Rechazar explicito y cancelar anticipado no suman falta (confirmaciones-sanciones, "que
    // NO es planton"): CanceladoAnticipado es la cancelacion de un turno ya confirmado pero
    // antes de reconfirmar o con 24 h o mas de margen (ticket 07, InscripcionService/
    // PracticaService deciden cual de los dos motivos corresponde antes de llamar a CaerAsync).
    private static readonly Dictionary<MotivoCaidaEmparejamiento, MotivoPlanton?> PlantonPorMotivo = new()
    {
        [MotivoCaidaEmparejamiento.NoAceptado] = MotivoPlanton.NoAceptoPropuesta,
        [MotivoCaidaEmparejamiento.NoReconfirmo] = MotivoPlanton.NoReconfirmo,
        [MotivoCaidaEmparejamiento.Cancelado] = MotivoPlanton.CancelacionTardia,
        [MotivoCaidaEmparejamiento.Rechazado] = null,
        [MotivoCaidaEmparejamiento.CanceladoAnticipado] = null
    };

    /// <summary>
    /// Quien no aceptó a tiempo, a partir de que lado(s) sí lo hicieron. Ambos nulos ->
    /// ninguno aceptó -> Ambos. Nunca se llama con los dos aceptados: eso ya habría confirmado.
    /// </summary>
    public static ParteResponsableCaida PorAceptacionVencida(Emparejamiento e) =>
        (e.AceptadoEstudianteEn is not null, e.AceptadoPacienteEn is not null) switch
        {
            (false, false) => ParteResponsableCaida.Ambos,
            (true, false) => ParteResponsableCaida.Paciente,
            (false, true) => ParteResponsableCaida.Estudiante,
            (true, true) => throw new InvalidOperationException(
                $"Emparejamiento {e.Id}: las dos partes ya aceptaron, no debería estar vencido.")
        };

    /// <summary>Mismo criterio que <see cref="PorAceptacionVencida"/>, pero con la reconfirmación.</summary>
    public static ParteResponsableCaida PorReconfirmacionVencida(Emparejamiento e) =>
        (e.ReconfirmadoEstudianteEn is not null, e.ReconfirmadoPacienteEn is not null) switch
        {
            (false, false) => ParteResponsableCaida.Ambos,
            (true, false) => ParteResponsableCaida.Paciente,
            (false, true) => ParteResponsableCaida.Estudiante,
            (true, true) => throw new InvalidOperationException(
                $"Emparejamiento {e.Id}: las dos partes ya reconfirmaron, no debería estar vencido.")
        };

    public static async Task AplicarAsync(
        AppDbContext db,
        IPlantonService plantones,
        Emparejamiento emparejamiento,
        MotivoCaidaEmparejamiento motivo,
        ParteResponsableCaida parteResponsable,
        DateTime ahora)
    {
        var entradaEstudiante = emparejamiento.EntradaEstudiante;
        var entradaPaciente = emparejamiento.EntradaPaciente;
        var canalId = entradaEstudiante.CanalId;

        var falloEstudiante = parteResponsable is ParteResponsableCaida.Estudiante or ParteResponsableCaida.Ambos;
        var falloPaciente = parteResponsable is ParteResponsableCaida.Paciente or ParteResponsableCaida.Ambos;

        emparejamiento.Estado = EstadoEmparejamiento.Caido;
        emparejamiento.MotivoCaida = motivo;
        emparejamiento.ParteResponsable = parteResponsable;

        // Quien fallo sale de la cola (Cancelada: para volver tiene que anotarse de nuevo).
        // Quien cumplio vuelve a Esperando con su FechaIngreso original: no se toca, ya la tenia.
        entradaEstudiante.Estado = falloEstudiante ? EstadoEntradaCola.Cancelada : EstadoEntradaCola.Esperando;
        entradaPaciente.Estado = falloPaciente ? EstadoEntradaCola.Cancelada : EstadoEntradaCola.Esperando;

        if (emparejamiento.PracticaClinicaId is int practicaId)
            await CancelarPracticaAsync(db, practicaId, motivo, ahora);

        var motivoPlanton = PlantonPorMotivo[motivo];
        if (motivoPlanton is MotivoPlanton mp)
        {
            if (falloEstudiante)
                await plantones.RegistrarSinGuardarAsync(entradaEstudiante.EstudianteId!.Value, canalId, mp, emparejamiento.Id);
            if (falloPaciente)
                await plantones.RegistrarSinGuardarAsync(entradaPaciente.ClienteId!.Value, canalId, mp, emparejamiento.Id);
        }
    }

    // La practica/inscripcion de un emparejamiento confirmado que cae: Cancelada con el
    // motivo, nunca vuelve a Publicada (nadie la publico: nacio de la cola).
    private static async Task CancelarPracticaAsync(
        AppDbContext db, int practicaId, MotivoCaidaEmparejamiento motivo, DateTime ahora)
    {
        var practica = await db.PracticasClinicas
            .Include(p => p.Inscripciones)
            .FirstAsync(p => p.Id == practicaId);

        var motivoTexto = DescribirMotivo(motivo);
        practica.Estado = EstadoPracticaClinica.Cancelada;
        practica.FechaCancelacion = ahora;
        practica.MotivoCancelacion = motivoTexto;

        var vigente = practica.Inscripciones.FirstOrDefault(i => i.Estado == EstadoInscripcionPractica.Inscripta);
        if (vigente is not null)
        {
            vigente.Estado = EstadoInscripcionPractica.Cancelada;
            vigente.FechaCancelacion = ahora;
            vigente.MotivoCancelacion = motivoTexto;
        }
    }

    private static string DescribirMotivo(MotivoCaidaEmparejamiento motivo) => motivo switch
    {
        MotivoCaidaEmparejamiento.NoReconfirmo => "El turno cayó: no se reconfirmó antes del plazo.",
        MotivoCaidaEmparejamiento.Cancelado => "El turno se canceló.",
        MotivoCaidaEmparejamiento.CanceladoAnticipado => "El turno se canceló.",
        MotivoCaidaEmparejamiento.NoAceptado => "El emparejamiento cayó antes de confirmarse.",
        _ => "El emparejamiento cayó."
    };
}
