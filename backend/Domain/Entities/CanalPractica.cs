using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Domain.Entities;

// Tipo de practica que empareja una cola del Banco de Turnos (ej. "Extraccion de muela").
// UNIQUE (materia_id, nombre) — configurado en AppDbContext.
[Table("canal_practica")]
public class CanalPractica
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("materia_id")]
    public int MateriaId { get; set; }

    [Column("nombre")]
    public string Nombre { get; set; } = null!;

    [Column("tipo_paciente")]
    public TipoPaciente TipoPaciente { get; set; }

    [Column("duracion_minutos")]
    public int DuracionMinutos { get; set; }

    [Column("requisitos_previos", TypeName = "text")]
    public string? RequisitosPrevios { get; set; }

    // Baja logica: las entradas y emparejamientos ya creados lo siguen referenciando.
    [Column("activo")]
    public bool Activo { get; set; } = true;

    // Navegacion
    public Materia Materia { get; set; } = null!;
    public ICollection<EntradaCola> Entradas { get; set; } = new List<EntradaCola>();
}
