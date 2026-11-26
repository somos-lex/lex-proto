using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Lex.Api.Domain.Entities;

// Suspension vigente de una persona en un canal (30 dias por defecto desde el tercer
// Planton). No afecta otros canales ni la publicacion de practicas del flujo actual.
// Vigente si Hasta > ahora; se resuelve al leer, no hay job que la borre ni la actualice.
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

    // Navegacion
    public Usuario Usuario { get; set; } = null!;
    public CanalPractica Canal { get; set; } = null!;
}
