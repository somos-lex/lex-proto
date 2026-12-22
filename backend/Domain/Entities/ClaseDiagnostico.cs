using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Domain.Entities;

// Clase de diagnostico (ODO-02): la facultad la publica con cupo, semanas antes, y los
// clientes anotan a sus pacientes. Queda atada a una carrera (no a una materia): es el paso
// previo a derivar al paciente a un canal de colas. Cupo, duracion y fechas tienen CHECK en
// la base (AppDbContext). Fechas en UTC.
[Table("clase_diagnostico")]
public class ClaseDiagnostico
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("carrera_id")]
    public int CarreraId { get; set; }

    [Required]
    [MaxLength(200)]
    [Column("titulo")]
    public string Titulo { get; set; } = null!;

    [Column("fecha_hora_inicio")]
    public DateTime FechaHoraInicio { get; set; }

    [Column("duracion_minutos")]
    public int DuracionMinutos { get; set; }

    [Required]
    [MaxLength(300)]
    [Column("lugar")]
    public string Lugar { get; set; } = null!;

    [Column("indicaciones")]
    public string? Indicaciones { get; set; }

    [Column("cupo")]
    public int Cupo { get; set; }

    [Column("inscripcion_desde")]
    public DateTime InscripcionDesde { get; set; }

    [Column("inscripcion_hasta")]
    public DateTime InscripcionHasta { get; set; }

    [Column("estado")]
    public EstadoClaseDiagnostico Estado { get; set; } = EstadoClaseDiagnostico.Publicada;

    [Column("creada_por_usuario_id")]
    public int CreadaPorUsuarioId { get; set; }

    [Column("fecha_creacion")]
    public DateTime FechaCreacion { get; set; }

    // Navegacion
    public Carrera Carrera { get; set; } = null!;
    public Usuario CreadaPor { get; set; } = null!;
    public ICollection<InscripcionDiagnostico> Inscripciones { get; set; } = new List<InscripcionDiagnostico>();
}
