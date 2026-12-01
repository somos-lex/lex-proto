using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Domain.Entities;

// Propuesta que une una EntradaCola de estudiante con una de paciente. Los indices unicos
// parciales ux_emparejamiento_entrada_estudiante_vivo / ux_emparejamiento_entrada_paciente_vivo
// (AppDbContext) impiden que una misma entrada quede en dos emparejamientos vivos
// (PendienteAceptacion o Confirmado) a la vez.
//
// Al confirmarse (ambos aceptan) crea la PracticaClinica: PracticaClinicaId queda lleno
// desde ese momento. PracticaClinica.EmparejamientoId es la vuelta: marca que esa practica
// nacio de una cola (ver comentario ahi sobre las dos FK).
[Table("emparejamiento")]
public class Emparejamiento
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("entrada_estudiante_id")]
    public int EntradaEstudianteId { get; set; }

    [Column("entrada_paciente_id")]
    public int EntradaPacienteId { get; set; }

    // Momento en que el algoritmo de emparejamiento creo esta propuesta.
    [Column("fecha_propuesta")]
    public DateTime FechaPropuesta { get; set; }

    // Horario de turno propuesto (ya elegido por el algoritmo).
    [Column("fecha_hora_propuesta")]
    public DateTime FechaHoraPropuesta { get; set; }

    // Plazo de aceptacion: FechaPropuesta + 24 h por defecto (ColasOptions.PlazoAceptacionHoras).
    [Column("vence_aceptacion_en")]
    public DateTime VenceAceptacionEn { get; set; }

    [Column("aceptado_estudiante_en")]
    public DateTime? AceptadoEstudianteEn { get; set; }

    [Column("aceptado_paciente_en")]
    public DateTime? AceptadoPacienteEn { get; set; }

    // Ventana de reconfirmacion (hasta 24 h antes del turno). Se completa al confirmarse.
    [Column("reconfirmar_hasta")]
    public DateTime? ReconfirmarHasta { get; set; }

    [Column("reconfirmado_estudiante_en")]
    public DateTime? ReconfirmadoEstudianteEn { get; set; }

    [Column("reconfirmado_paciente_en")]
    public DateTime? ReconfirmadoPacienteEn { get; set; }

    [Column("estado")]
    public EstadoEmparejamiento Estado { get; set; } = EstadoEmparejamiento.PendienteAceptacion;

    // Solo si Estado = Caido.
    [Column("motivo_caida")]
    public MotivoCaidaEmparejamiento? MotivoCaida { get; set; }

    // Solo si Estado = Caido: de aca sale quien recibe el Planton y quien vuelve a la cola.
    [Column("parte_responsable")]
    public ParteResponsableCaida? ParteResponsable { get; set; }

    // Se completa al confirmarse (Estado = Confirmado).
    [Column("practica_clinica_id")]
    public int? PracticaClinicaId { get; set; }

    // Navegacion
    public EntradaCola EntradaEstudiante { get; set; } = null!;
    public EntradaCola EntradaPaciente { get; set; } = null!;
    public PracticaClinica? PracticaClinica { get; set; }
}
