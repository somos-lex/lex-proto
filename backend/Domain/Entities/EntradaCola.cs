using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Domain.Entities;

// Alguien esperando en un canal, de cualquiera de los dos lados (discriminador Lado). El
// CHECK ck_entrada_cola_lado (AppDbContext) obliga a que EstudianteId este lleno solo si
// Lado = Estudiante, y ClienteId + PacienteId solo si Lado = Paciente.
//
// Orden de espera por FechaIngreso: una entrada que vuelve a Esperando tras un plantón
// ajeno conserva la suya (no se renueva). Una entrada vencida (VenceEn pasado) se resuelve
// a Cancelada al leer, igual que PracticaClinica.Vencida: ese estado nunca se persiste.
[Table("entrada_cola")]
public class EntradaCola
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("canal_id")]
    public int CanalId { get; set; }

    [Column("lado")]
    public LadoEntradaCola Lado { get; set; }

    // Solo Lado = Estudiante.
    [Column("estudiante_id")]
    public int? EstudianteId { get; set; }

    // Solo Lado = Paciente: perfil de cliente que responde por el paciente.
    [Column("cliente_id")]
    public int? ClienteId { get; set; }

    // Solo Lado = Paciente.
    [Column("paciente_id")]
    public int? PacienteId { get; set; }

    [Column("estado")]
    public EstadoEntradaCola Estado { get; set; } = EstadoEntradaCola.Esperando;

    [Column("fecha_ingreso")]
    public DateTime FechaIngreso { get; set; }

    // fecha_ingreso + 45 dias por defecto (ColasOptions.VigenciaEntradaDias), renovable.
    [Column("vence_en")]
    public DateTime VenceEn { get; set; }

    // Solo Lado = Estudiante: catedra, aula o clinica donde se hace la practica. Lo exige
    // la PracticaClinica que nace al confirmarse el emparejamiento.
    [Column("lugar")]
    public string? Lugar { get; set; }

    // Solo Lado = Paciente: se aceptan al anotarse, igual que InscripcionPractica.RequisitosAceptados hoy.
    [Column("requisitos_aceptados")]
    public bool? RequisitosAceptados { get; set; }

    [Column("fecha_aceptacion_requisitos")]
    public DateTime? FechaAceptacionRequisitos { get; set; }

    // Navegacion
    public CanalPractica Canal { get; set; } = null!;
    public PerfilEstudiante? Estudiante { get; set; }
    public PerfilCliente? Cliente { get; set; }
    public Paciente? Paciente { get; set; }
    public ICollection<FranjaEntrada> Franjas { get; set; } = new List<FranjaEntrada>();
}
