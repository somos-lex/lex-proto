using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Domain.Entities;

// Falta registrada en un canal: cuenta para la sancion de SuspensionCanal (3 plantones del
// mismo usuario en ese canal dentro de los ultimos 90 dias). Rige igual para estudiantes y
// pacientes: UsuarioId identifica a cualquiera de los dos por su usuario base.
[Table("planton")]
public class Planton
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("usuario_id")]
    public int UsuarioId { get; set; }

    [Column("canal_id")]
    public int CanalId { get; set; }

    [Column("motivo")]
    public MotivoPlanton Motivo { get; set; }

    [Column("emparejamiento_id")]
    public int EmparejamientoId { get; set; }

    [Column("fecha")]
    public DateTime Fecha { get; set; }

    // Navegacion
    public Usuario Usuario { get; set; } = null!;
    public CanalPractica Canal { get; set; } = null!;
    public Emparejamiento Emparejamiento { get; set; } = null!;
}
