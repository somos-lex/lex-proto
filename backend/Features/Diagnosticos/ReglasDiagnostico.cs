using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;

namespace Lex.Api.Features.Diagnosticos;

// Reglas puras de una clase de diagnostico y sus inscripciones, sin base de datos: las usan
// el service (con la clase cargada y bloqueada) y la proyeccion de respuestas. Todo lo que
// depende del tiempo recibe "ahora" desde IReloj.
//
// Sin cron: lo que vence se resuelve cuando alguien consulta u opera sobre la clase
// (Resolver), igual que las practicas vencidas.
public static class ReglasDiagnostico
{
    // Las clases de diagnostico son solo para personas (pacientes Humano). El mensaje nombra
    // la carrera de la clase: con Odontologia queda igual al texto del ticket.
    public static string SoloPersonas(string carrera) =>
        $"Las clases de diagnóstico de {carrera} son solo para personas.";

    // Las que ocupan un lugar del cupo. Asistio y Ausente solo existen despues del inicio,
    // pero siguen contando para que el cupo libre de una clase pasada no "reaparezca".
    public static bool OcupaLugar(EstadoInscripcionDiagnostico estado) =>
        estado is EstadoInscripcionDiagnostico.Inscripta
            or EstadoInscripcionDiagnostico.Confirmada
            or EstadoInscripcionDiagnostico.Asistio
            or EstadoInscripcionDiagnostico.Ausente;

    // Las activas: la unica inscripcion permitida por paciente (indice unico parcial).
    public static bool EstaActiva(EstadoInscripcionDiagnostico estado) =>
        estado is EstadoInscripcionDiagnostico.Inscripta
            or EstadoInscripcionDiagnostico.EnEspera
            or EstadoInscripcionDiagnostico.Confirmada;

    public static DateTime Fin(ClaseDiagnostico clase) =>
        clase.FechaHoraInicio.AddMinutes(clase.DuracionMinutos);

    public static bool Empezo(ClaseDiagnostico clase, DateTime ahora) =>
        ahora >= clase.FechaHoraInicio;

    public static DateTime ConfirmacionDesde(ClaseDiagnostico clase, DiagnosticoOptions opciones) =>
        clase.FechaHoraInicio.AddHours(-opciones.ConfirmacionDesdeHorasAntes);

    public static DateTime ConfirmacionHasta(ClaseDiagnostico clase, DiagnosticoOptions opciones) =>
        clase.FechaHoraInicio.AddHours(-opciones.ConfirmacionHastaHorasAntes);

    // Quien entra al cupo despues del cierre de la confirmacion ya no tiene tiempo de
    // confirmar: queda Confirmada directo.
    public static EstadoInscripcionDiagnostico EstadoAlEntrarAlCupo(
        ClaseDiagnostico clase, DateTime ahora, DiagnosticoOptions opciones) =>
        ahora >= ConfirmacionHasta(clase, opciones)
            ? EstadoInscripcionDiagnostico.Confirmada
            : EstadoInscripcionDiagnostico.Inscripta;

    public static bool InscripcionAbierta(ClaseDiagnostico clase, DateTime ahora) =>
        clase.Estado == EstadoClaseDiagnostico.Publicada
        && ahora >= clase.InscripcionDesde
        && ahora <= clase.InscripcionHasta
        && !Empezo(clase, ahora);

    // Pone al dia una clase cargada con sus inscripciones (trackeadas). Devuelve true si
    // cambio algo, en este orden:
    //   1. Al cerrar la confirmacion (24 h antes), quien sigue Inscripta pierde el lugar
    //      (Cancelada, NoConfirmo).
    //   2. Una clase Publicada que ya termino pasa a Realizada.
    //   3. La espera sube a los lugares libres (Confirmada directo si ya cerro la confirmacion).
    public static bool Resolver(ClaseDiagnostico clase, DateTime ahora, DiagnosticoOptions opciones)
    {
        var cambio = false;

        if (clase.Estado != EstadoClaseDiagnostico.Cancelada && ahora >= ConfirmacionHasta(clase, opciones))
        {
            foreach (var inscripcion in clase.Inscripciones.Where(i => i.Estado == EstadoInscripcionDiagnostico.Inscripta))
            {
                inscripcion.Estado = EstadoInscripcionDiagnostico.Cancelada;
                inscripcion.MotivoCancelacion = MotivoCancelacionInscripcion.NoConfirmo;
                cambio = true;
            }
        }

        if (clase.Estado == EstadoClaseDiagnostico.Publicada && ahora >= Fin(clase))
        {
            clase.Estado = EstadoClaseDiagnostico.Realizada;
            cambio = true;
        }

        return LlenarCupo(clase, ahora, opciones) || cambio;
    }

    // Sube a la espera, por orden de llegada, mientras haya lugares libres. Solo antes del
    // inicio de una clase Publicada: despues no le serviria a nadie.
    public static bool LlenarCupo(ClaseDiagnostico clase, DateTime ahora, DiagnosticoOptions opciones)
    {
        if (clase.Estado != EstadoClaseDiagnostico.Publicada || Empezo(clase, ahora))
            return false;

        var libres = clase.Cupo - clase.Inscripciones.Count(i => OcupaLugar(i.Estado));
        if (libres <= 0)
            return false;

        var promovidas = clase.Inscripciones
            .Where(i => i.Estado == EstadoInscripcionDiagnostico.EnEspera)
            .OrderBy(i => i.FechaInscripcion).ThenBy(i => i.Id)
            .Take(libres)
            .ToList();

        foreach (var inscripcion in promovidas)
        {
            inscripcion.Estado = EstadoAlEntrarAlCupo(clase, ahora, opciones);
            inscripcion.FechaPromocion = ahora;
        }

        return promovidas.Count > 0;
    }
}
