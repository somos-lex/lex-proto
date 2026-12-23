using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Domain.Entities;

// Un paciente Apto en su clase de diagnostico, derivado a un tipo de clase (un canal de
// practica) y esperando fecha (ODO-03). Una por inscripcion (UNIQUE inscripcion_diagnostico_id).
// No usa EntradaCola: esa tabla exige franjas semanales y emparejamiento automatico.
//
// Orden de la cola de un canal: FechaDerivacion (la mas antigua primero). VenceEn es
// informativo en esta etapa: no cancela nada al pasar.
[Table("derivacion_paciente")]
public class DerivacionPaciente
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("inscripcion_diagnostico_id")]
    public int InscripcionDiagnosticoId { get; set; }

    [Column("paciente_id")]
    public int PacienteId { get; set; }

    // Perfil de cliente responsable del paciente (PerfilCliente.UsuarioId).
    [Column("cliente_id")]
    public int ClienteId { get; set; }

    [Column("canal_id")]
    public int CanalId { get; set; }

    [Column("estado")]
    public EstadoDerivacion Estado { get; set; }

    [Column("fecha_derivacion")]
    public DateTime FechaDerivacion { get; set; }

    [Column("vence_en")]
    public DateTime VenceEn { get; set; }

    // Navegacion
    public InscripcionDiagnostico Inscripcion { get; set; } = null!;
    public Paciente Paciente { get; set; } = null!;
    public PerfilCliente Cliente { get; set; } = null!;
    public CanalPractica Canal { get; set; } = null!;
}
