namespace Lex.Api.Features.Colas;

// Parametros de negocio de las colas del Banco de Turnos. Se bindea desde la seccion
// "Colas" de configuracion (ver appsettings.example.json). Nada de esto se hardcodea como
// numero suelto en el motor de emparejamiento (tickets siguientes de esta serie).
public class ColasOptions
{
    public const string SectionName = "Colas";

    // Dias hacia adelante que recorre el emparejamiento buscando un horario en comun.
    public int HorizonteBusquedaDias { get; set; } = 28;

    // No se proponen horarios con menos de esta anticipacion desde "ahora".
    public int AnticipacionMinimaHoras { get; set; } = 48;

    // Plazo para aceptar una propuesta, desde que se crea.
    public int PlazoAceptacionHoras { get; set; } = 24;

    // Hasta cuanto antes del turno hay que reconfirmar un Emparejamiento Confirmado.
    public int ReconfirmacionHastaHorasAntes { get; set; } = 24;

    // Vigencia de una EntradaCola desde que se crea (renovable).
    public int VigenciaEntradaDias { get; set; } = 45;

    // Cantidad de plantones (en la ventana de abajo) que suspenden a una persona en el canal.
    public int PlantonesParaSuspender { get; set; } = 3;

    // Ventana hacia atras en la que cuentan los plantones para la sancion.
    public int VentanaPlantonesDias { get; set; } = 90;

    // Duracion de una SuspensionCanal, desde que se crea.
    public int DuracionSuspensionDias { get; set; } = 30;

    // Interruptor: con false se registran los plantones pero no se crean suspensiones.
    // Sale apagado hasta que exista una forma de avisar a las personas fuera de la app.
    public bool SancionesActivas { get; set; } = false;

    // Secreto requerido en el header X-Colas-Secreto para POST /api/internal/colas/procesar.
    // Si esta vacio o nulo, el endpoint responde 404 para no quedar expuesto por accidente.
    public string? SecretoProcesamiento { get; set; }
}
