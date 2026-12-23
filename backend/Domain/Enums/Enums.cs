namespace Lex.Api.Domain.Enums;

/// <summary>Subtipo de un perfil de cliente. (perfil_cliente.tipo_cliente)</summary>
public enum TipoCliente
{
    Particular = 0,
    Empresa = 1
}

/// <summary>Estado de verificacion de la relacion estudiante-carrera. (estudiante_carrera.estado_verificacion)</summary>
public enum EstadoVerificacion
{
    Pendiente = 0,
    Verificado = 1,
    Rechazado = 2
}

/// <summary>Estado de una solicitud de demanda abierta. (solicitud.estado)</summary>
public enum EstadoSolicitud
{
    Abierta = 0,
    Cerrada = 1,
    Cancelada = 2
}

/// <summary>Estado de una postulacion a una solicitud. (postulacion.estado)</summary>
public enum EstadoPostulacion
{
    Enviada = 0,
    Aceptada = 1,
    Rechazada = 2
}

/// <summary>
/// Estado del motor transaccional de un trabajo, unificado para las 3 verticales.
/// Se persiste como string (trabajo.estado). El significado por vertical se documenta
/// en README_ESTADOS_TRABAJO.md. La maquina de estados vive en TrabajoService (Shared).
/// </summary>
public enum EstadoTrabajo
{
    Pendiente = 0,   // Cliente contrato, estudiante aun no acepto
    Aceptado = 1,    // Estudiante acepto, aun no arranco
    EnCurso = 2,     // Trabajo iniciado (Salud requiere consentimiento firmado)
    Entregado = 3,   // Estudiante marco entrega (PC) o completo todas las sesiones (Clase/Salud)
    Completado = 4,  // Cliente confirmo y libero pago
    Cancelado = 5,   // Alguien cancelo antes de completar
    Disputa = 6      // Conflicto que requiere resolucion (admin/mediador)
}

/// <summary>Subtipo de un paciente de Salud. (paciente.tipo). Se persiste como string.</summary>
public enum TipoPaciente
{
    Humano,
    Animal
}

/// <summary>Estado del pago en escrow. (pago.estado). Se persiste como string.</summary>
public enum EstadoPago
{
    Retenido,             // Escrow activo
    ParcialmenteLiberado, // Reservado para Hito 2 (paquetes)
    Liberado,             // Todo liberado + comisión
    Reembolsado,          // Devuelto al cliente
    EnDisputa             // Bloqueado
}

/// <summary>Tipo de asiento en el libro de movimientos de un pago. (movimiento_pago.tipo). Se persiste como string.</summary>
public enum TipoMovimientoPago
{
    Retencion,            // Cliente paga
    LiberacionEstudiante, // Se libera al estudiante
    ComisionLex,          // Comisión LEX
    Reembolso,            // Devuelto al cliente
    Ajuste                // Corrección manual admin
}

/// <summary>
/// Vertical de un servicio. Reemplaza a la vieja tabla lookup 'tipo_servicio':
/// con la jerarquia TPT de Servicio, el tipo queda determinado por la subclase
/// concreta. Se persiste como string donde hace falta guardarlo (catalogo, solicitud).
/// </summary>
public enum TipoServicio
{
    ProyectoCerrado,
    Clase,
    Salud
}

/// <summary>Como entrega el estudiante un proyecto cerrado. (servicio_proyecto_cerrado.formato_entrega)</summary>
public enum FormatoEntrega
{
    Archivos,
    Link,
    Ambos
}

/// <summary>Nivel educativo al que apunta una clase. (servicio_clase.nivel)</summary>
public enum NivelClase
{
    Primario,
    Secundario,
    Universitario,
    Adulto,
    Idioma,
    Otro
}

/// <summary>Modalidad de cursada de una clase. (servicio_clase.modalidad)</summary>
public enum ModalidadClase
{
    Online,
    Presencial,
    Ambas
}

/// <summary>Donde se presta un servicio de salud. (servicio_salud.modalidad)</summary>
public enum ModalidadSalud
{
    Domicilio,
    Consultorio,
    Ambas
}

/// <summary>
/// Dia de la semana de un bloque de disponibilidad. (disponibilidad_estudiante.dia_semana).
/// Se persiste como string, asi que el valor subyacente no llega a la DB: arranca en 0
/// como cualquier enum de C#. El orden si importa en memoria (la semana se lista de lunes
/// a domingo); no confundir con System.DayOfWeek, que arranca en domingo. La conversion
/// entre ambos vive en TurnoService.
/// </summary>
public enum DiaSemana
{
    Lunes = 0,
    Martes = 1,
    Miercoles = 2,
    Jueves = 3,
    Viernes = 4,
    Sabado = 5,
    Domingo = 6
}

/// <summary>Estado de un turno agendado. (turno.estado). Se persiste como string.</summary>
public enum EstadoTurno
{
    Reservado,   // Cliente reservo, el estudiante aun no confirmo
    Confirmado,  // Estudiante confirmo (o auto-confirmado al contratar)
    Realizado,   // Turno cumplido
    Cancelado,   // Cancelado antes de la fecha
    Ausente      // El cliente no se presento
}

/// <summary>
/// Estado de una practica clinica del Banco de Turnos. (practica_clinica.estado). Se persiste
/// como string. Vencida NO se persiste nunca: es una Publicada cuya fecha ya paso, resuelta
/// al consultar (sin job programado). Ver README_PRACTICAS.md.
/// </summary>
public enum EstadoPracticaClinica
{
    Publicada,  // Esperando paciente
    Cubierta,   // Tiene una inscripcion vigente
    Realizada,  // El estudiante marco la asistencia y se emitio la constancia
    Cancelada,  // El estudiante la dio de baja antes de la fecha
    Vencida     // Calculado: Publicada con fecha pasada
}

/// <summary>
/// Estado de una inscripcion a una practica clinica. (inscripcion_practica.estado). Se
/// persiste como string. No hay estado de confirmacion: la inscripcion vale al crearse, y si
/// el paciente no sirve el estudiante la cancela.
/// </summary>
public enum EstadoInscripcionPractica
{
    Inscripta,
    Asistio,
    NoAsistio,
    Cancelada
}

/// <summary>Estado de una sesion dentro de un trabajo. (sesion.estado). Se persiste como string.</summary>
public enum EstadoSesion
{
    Pendiente,  // Turno programado, aun no ocurrio
    Realizada,  // El estudiante la marco completada (dispara liberacion fraccionada; Hito 2 Parte 3)
    Cancelada,  // El turno se cancelo antes de realizarse
    NoAsistio   // El cliente no se presento (el estudiante decide si igual libera el pago)
}

/// <summary>
/// Lado de una EntradaCola del Banco de Turnos (colas). (entrada_cola.lado). Se persiste
/// como string. El CHECK ck_entrada_cola_lado (AppDbContext) obliga a que estudiante_id
/// este lleno solo si Estudiante, y cliente_id + paciente_id solo si Paciente.
/// </summary>
public enum LadoEntradaCola
{
    Estudiante,
    Paciente
}

/// <summary>
/// Estado de una EntradaCola. (entrada_cola.estado). Se persiste como string. Igual que
/// EstadoPracticaClinica.Vencida, una entrada vencida (VenceEn pasado) NO se persiste como
/// tal: se resuelve a Cancelada al leer (sin job programado).
/// </summary>
public enum EstadoEntradaCola
{
    Esperando,
    EnPropuesta,
    Emparejada,
    Cancelada
}

/// <summary>
/// Estado de un Emparejamiento entre una EntradaCola de estudiante y una de paciente.
/// (emparejamiento.estado). Se persiste como string.
/// </summary>
public enum EstadoEmparejamiento
{
    PendienteAceptacion,
    Confirmado,
    Caido,
    Realizado
}

/// <summary>
/// Motivo por el que cayo un Emparejamiento. (emparejamiento.motivo_caida). Se persiste como
/// string (sin CHECK en la base: agregar un valor nuevo no requiere migracion).
///
/// Cancelado vs CanceladoAnticipado (ticket 07, integracion con el flujo actual): una
/// cancelacion de un turno ya confirmado es planton SOLO si quien cancela ya habia
/// reconfirmado y faltan menos de 24 h para el turno (confirmaciones-sanciones). Antes de
/// eso, quien cancela igual pierde el lugar pero sin planton: por eso hace falta un motivo
/// propio en vez de reusar Rechazado (que es un concepto distinto, previo a la confirmacion).
/// </summary>
public enum MotivoCaidaEmparejamiento
{
    Rechazado,
    NoAceptado,
    NoReconfirmo,
    Cancelado,
    CanceladoAnticipado
}

/// <summary>
/// Quien es responsable de la caida de un Emparejamiento; de ahi sale quien recibe el
/// Planton. (emparejamiento.parte_responsable). Se persiste como string.
/// </summary>
public enum ParteResponsableCaida
{
    Estudiante,
    Paciente,
    Ambos,
    Ninguna
}

/// <summary>Motivo de un Planton registrado en un canal del Banco de Turnos. (planton.motivo). Se persiste como string.</summary>
public enum MotivoPlanton
{
    NoAceptoPropuesta,
    NoReconfirmo,
    CancelacionTardia,
    NoAsistio
}

/// <summary>
/// Estado de una ClaseDiagnostico (clase_diagnostico.estado). Se persiste como string.
/// Realizada se resuelve sin cron: una clase Publicada que ya termino (inicio + duracion)
/// pasa a Realizada al consultarla u operar sobre ella. "En curso" no es un estado: el
/// frontend lo calcula con la fecha y la duracion.
/// </summary>
public enum EstadoClaseDiagnostico
{
    Publicada,
    Realizada,
    Cancelada
}

/// <summary>
/// Estado de una InscripcionDiagnostico (inscripcion_diagnostico.estado). Se persiste como
/// string. Activas (ocupan la unica inscripcion permitida por paciente): Inscripta,
/// EnEspera y Confirmada. Ocupan lugar del cupo: Inscripta y Confirmada.
/// </summary>
public enum EstadoInscripcionDiagnostico
{
    Inscripta,
    EnEspera,
    Confirmada,
    Asistio,
    Ausente,
    Cancelada
}

/// <summary>
/// Por que se cancelo una InscripcionDiagnostico (inscripcion_diagnostico.motivo_cancelacion).
/// Se persiste como string; solo tiene valor si el estado es Cancelada.
/// </summary>
public enum MotivoCancelacionInscripcion
{
    PorElPaciente,
    NoConfirmo,
    ClaseCancelada
}

/// <summary>
/// Resultado de una clase de diagnostico para una inscripcion Asistio
/// (inscripcion_diagnostico.resultado, ODO-03). Se persiste como string; nulo hasta que la
/// facultad lo registra.
/// </summary>
public enum ResultadoDiagnostico
{
    Apto,
    NoApto
}

/// <summary>
/// Estado de una DerivacionPaciente (derivacion_paciente.estado, ODO-03). Se persiste como
/// string. En esta etapa solo se usan EnCola y Cancelada; Asignada y Realizada llegan con la
/// asignacion de fecha (sprint 2).
/// </summary>
public enum EstadoDerivacion
{
    EnCola,
    Asignada,
    Realizada,
    Cancelada
}
