namespace Lex.Api.Features.Diagnosticos;

// Parametros de las clases de diagnostico (ODO-02). Se bindea desde la seccion "Diagnostico"
// de configuracion (ver appsettings.example.json). El bloqueo por ausencias rige siempre;
// sus numeros son una propuesta hasta confirmarlos con la catedra.
public class DiagnosticoOptions
{
    public const string SectionName = "Diagnostico";

    // La confirmacion abre esta cantidad de horas antes del inicio de la clase.
    public int ConfirmacionDesdeHorasAntes { get; set; } = 72;

    // Y cierra esta cantidad de horas antes. Quien no confirmo para entonces pierde el
    // lugar (Cancelada, NoConfirmo); quien entra al cupo despues queda Confirmada directo.
    public int ConfirmacionHastaHorasAntes { get; set; } = 24;

    // Bloqueo por ausencias (siempre activo): ausencias del mismo paciente, en la ventana
    // de abajo, que bloquean nuevas inscripciones.
    public int AusenciasParaBloquear { get; set; } = 2;

    // Ventana hacia atras en la que cuentan las ausencias.
    public int VentanaAusenciasDias { get; set; } = 90;

    // Duracion del bloqueo, contada desde la ultima ausencia.
    public int DuracionBloqueoDias { get; set; } = 14;

    // Vigencia de una derivacion a un tipo de clase (ODO-03), desde que se crea. Es
    // informativa (VenceEn): en esta etapa no cancela nada al pasar.
    public int VigenciaDerivacionDias { get; set; } = 45;

    // Interruptor (ODO-03): encendido, un paciente solo se anota en la cola de un canal si
    // tiene una derivacion EnCola a ese canal. Sale apagado: todo sigue como antes.
    public bool ExigirDiagnostico { get; set; } = false;
}
