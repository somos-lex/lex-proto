using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Domain.Entities;

// Un paciente anotado en una ClaseDiagnostico por su cliente responsable. Cancelar no la
// borra: pasa a Cancelada con su motivo, y queda como historial. Un paciente tiene una sola
// inscripcion activa (Inscripta, EnEspera o Confirmada) a la vez: lo garantiza el indice
// unico parcial ux_inscripcion_diagnostico_paciente_activa (AppDbContext).
//
// Orden de la espera: FechaInscripcion (la mas antigua sube primero).
[Table("inscripcion_diagnostico")]
public class InscripcionDiagnostico
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("clase_diagnostico_id")]
    public int ClaseDiagnosticoId { get; set; }

    [Column("paciente_id")]
    public int PacienteId { get; set; }

    // Perfil de cliente que anoto al paciente (PerfilCliente.UsuarioId).
    [Column("cliente_id")]
    public int ClienteId { get; set; }

    [Column("estado")]
    public EstadoInscripcionDiagnostico Estado { get; set; }

    // Solo con Estado = Cancelada.
    [Column("motivo_cancelacion")]
    public MotivoCancelacionInscripcion? MotivoCancelacion { get; set; }

    [Column("fecha_inscripcion")]
    public DateTime FechaInscripcion { get; set; }

    [Column("fecha_confirmacion")]
    public DateTime? FechaConfirmacion { get; set; }

    // Cuando subio de la espera a un lugar del cupo.
    [Column("fecha_promocion")]
    public DateTime? FechaPromocion { get; set; }

    // Resultado de la clase (ODO-03): solo sobre una inscripcion Asistio; nulo hasta que se
    // registra. No es un dato clinico.
    [Column("resultado")]
    public ResultadoDiagnostico? Resultado { get; set; }

    // Texto corto para el paciente (lo ve en "mis diagnosticos"). No reemplaza ninguna nota
    // clinica: esas no se guardan.
    [MaxLength(300)]
    [Column("observacion_paciente")]
    public string? ObservacionPaciente { get; set; }

    // Navegacion
    public ClaseDiagnostico Clase { get; set; } = null!;
    public Paciente Paciente { get; set; } = null!;
    public PerfilCliente Cliente { get; set; } = null!;
    public DerivacionPaciente? Derivacion { get; set; }
}
