using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Lex.Api.Domain.Entities;

// Suspension vigente de una persona en un canal (30 dias por defecto desde el tercer
// Planton). No afecta otros canales ni la publicacion de practicas del flujo actual.
// Vigente si Hasta > ahora; se resuelve al leer, no hay job que la borre ni la actualice.
// Si un Admin la levanta anticipadamente, Hasta pasa a ese instante y queda constancia de
// quien la levanto y cuando.
[Table("suspension_canal")]
public class SuspensionCanal
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("usuario_id")]
    public int UsuarioId { get; set; }

    [Column("canal_id")]
    public int CanalId { get; set; }

    [Column("fecha_creacion")]
    public DateTime FechaCreacion { get; set; }

    [Column("hasta")]
    public DateTime Hasta { get; set; }

    // Traza de levantamiento anticipado por un Admin (ticket 08). Null si vencio o sigue activa.
    [Column("levantada_por_usuario_id")]
    public int? LevantadaPorUsuarioId { get; set; }

    [Column("levantada_en")]
    public DateTime? LevantadaEn { get; set; }

    // Navegacion
    public Usuario Usuario { get; set; } = null!;
    public CanalPractica Canal { get; set; } = null!;
    public Usuario? LevantadaPor { get; set; }
}
