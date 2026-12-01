using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Domain.Entities;

// Franja semanal de disponibilidad de una EntradaCola. Copia el formato (dia + horas
// locales de Argentina) de DisponibilidadEstudiante, pero es propia de cada entrada: los
// horarios de una catedra no son los de las clases particulares del mismo estudiante (ver
// el modelo de Colas sobre por que no se reutiliza esa tabla).
[Table("franja_entrada")]
public class FranjaEntrada
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("entrada_id")]
    public int EntradaId { get; set; }

    [Column("dia_semana")]
    public DiaSemana DiaSemana { get; set; }

    // TimeOnly -> 'time without time zone' en Postgres: hora local de Argentina sin fecha.
    [Column("hora_inicio")]
    public TimeOnly HoraInicio { get; set; }

    [Column("hora_fin")]
    public TimeOnly HoraFin { get; set; }

    // Navegacion
    public EntradaCola Entrada { get; set; } = null!;
}
