// Colas del Banco de Turnos: canales de práctica, anotaciones por franjas y emparejamientos.
// Espeja CanalDtos, CanalController, EntradaDtos, EntradaController, ColaController,
// EmparejamientoDtos y EmparejamientoController del backend.
//
// Ningún tipo de este archivo lleva precio ni arancel: el módulo no toca dinero.

import { apiFetch } from "./api";
import type { DiaSemana } from "./disponibilidad";
import type { TipoPaciente } from "./pacientes";

export type LadoEntradaCola = "Estudiante" | "Paciente";

export type EstadoEntradaCola =
  | "Esperando"
  | "EnPropuesta"
  | "Emparejada"
  | "Cancelada";

export type EstadoEmparejamiento =
  | "PendienteAceptacion"
  | "Confirmado"
  | "Caido"
  | "Realizado";

export type MotivoCaidaEmparejamiento =
  | "Rechazado"
  | "NoAceptado"
  | "NoReconfirmo"
  | "Cancelado";

export type ParteResponsableCaida =
  | "Estudiante"
  | "Paciente"
  | "Ambos"
  | "Ninguna";

export interface CanalResponse {
  id: number;
  materiaId: number;
  materiaNombre: string;
  carreraId: number;
  carreraNombre: string;
  nombre: string;
  tipoPaciente: TipoPaciente;
  duracionMinutos: number;
  requisitosPrevios: string | null;
  activo: boolean;
  estudiantesEsperando: number;
  pacientesEsperando: number;
}

export interface FranjaRequest {
  diaSemana: DiaSemana;
  horaInicio: string; // HH:mm:ss (local AR)
  horaFin: string; // HH:mm:ss (local AR)
}

export interface FranjaResponse {
  id: number;
  diaSemana: DiaSemana;
  horaInicio: string; // HH:mm:ss (local AR)
  horaFin: string; // HH:mm:ss (local AR)
}

export interface AnotarseEstudianteRequest {
  lugar: string;
  franjas: FranjaRequest[];
}

export interface AnotarsePacienteRequest {
  pacienteId: number;
  requisitosAceptados: boolean;
  franjas: FranjaRequest[];
}

export interface ActualizarFranjasRequest {
  franjas: FranjaRequest[];
}

export interface EntradaResponse {
  id: number;
  canalId: number;
  canalNombre: string;
  lado: LadoEntradaCola;
  estado: EstadoEntradaCola;
  fechaIngreso: string; // ISO UTC
  venceEn: string; // ISO UTC
  lugar: string | null;
  pacienteId: number | null;
  pacienteNombre: string | null;
  requisitosAceptados: boolean | null;
  fechaAceptacionRequisitos: string | null; // ISO UTC
  franjas: FranjaResponse[];
}

export interface EmparejamientoResponse {
  id: number;
  canalId: number;
  canalNombre: string;
  lado: LadoEntradaCola;
  estado: EstadoEmparejamiento;
  fechaHoraPropuesta: string; // ISO UTC
  venceAceptacionEn: string; // ISO UTC
  acepte: boolean;
  aceptoElOtro: boolean;
  reconfirmarHasta: string | null; // ISO UTC
  reconfirme: boolean;
  reconfirmoElOtro: boolean;
  motivoCaida: MotivoCaidaEmparejamiento | null;
  parteResponsable: ParteResponsableCaida | null;
  practicaClinicaId: number | null;
  lugar: string;
  estudianteId: number;
  estudianteNombre: string;
  pacienteNombre: string;
}

// --- Canales -------------------------------------------------------------------

export function listarCanales(carreraId?: number): Promise<CanalResponse[]> {
  const qs = carreraId ? `?carreraId=${carreraId}` : "";
  return apiFetch<CanalResponse[]>(`/api/canales${qs}`, { auth: false });
}

export function obtenerCanal(id: number): Promise<CanalResponse> {
  return apiFetch<CanalResponse>(`/api/canales/${id}`, { auth: false });
}

// --- Entradas en cola ----------------------------------------------------------

export function anotarseComoEstudiante(
  canalId: number,
  request: AnotarseEstudianteRequest,
): Promise<EntradaResponse> {
  return apiFetch<EntradaResponse>(`/api/canales/${canalId}/cola/estudiante`, {
    method: "POST",
    body: request,
  });
}

export function anotarseComoPaciente(
  canalId: number,
  request: AnotarsePacienteRequest,
): Promise<EntradaResponse> {
  return apiFetch<EntradaResponse>(`/api/canales/${canalId}/cola/paciente`, {
    method: "POST",
    body: request,
  });
}

export function listarMisEntradas(): Promise<EntradaResponse[]> {
  return apiFetch<EntradaResponse[]>("/api/cola/mias");
}

export function actualizarFranjasEntrada(
  id: number,
  request: ActualizarFranjasRequest,
): Promise<EntradaResponse> {
  return apiFetch<EntradaResponse>(`/api/cola/${id}/franjas`, {
    method: "PUT",
    body: request,
  });
}

export function renovarEntrada(id: number): Promise<EntradaResponse> {
  return apiFetch<EntradaResponse>(`/api/cola/${id}/renovar`, {
    method: "POST",
  });
}

export function cancelarEntrada(id: number): Promise<EntradaResponse> {
  return apiFetch<EntradaResponse>(`/api/cola/${id}/cancelar`, {
    method: "POST",
  });
}

// --- Emparejamientos -----------------------------------------------------------

export function listarMisEmparejamientos(): Promise<EmparejamientoResponse[]> {
  return apiFetch<EmparejamientoResponse[]>("/api/emparejamientos/mios");
}

export function aceptarEmparejamiento(id: number): Promise<EmparejamientoResponse> {
  return apiFetch<EmparejamientoResponse>(`/api/emparejamientos/${id}/aceptar`, {
    method: "POST",
  });
}

export function rechazarEmparejamiento(id: number): Promise<EmparejamientoResponse> {
  return apiFetch<EmparejamientoResponse>(`/api/emparejamientos/${id}/rechazar`, {
    method: "POST",
  });
}

export function reconfirmarEmparejamiento(id: number): Promise<EmparejamientoResponse> {
  return apiFetch<EmparejamientoResponse>(`/api/emparejamientos/${id}/reconfirmar`, {
    method: "POST",
  });
}

// --- Reglas de estado, caídas y reloj ------------------------------------------

/** Verdadero cuando el usuario autenticado tiene una acción pendiente sobre el emparejamiento. */
export function teTocaEmparejamiento(e: EmparejamientoResponse): boolean {
  if (e.estado === "PendienteAceptacion" && !e.acepte) return true;
  if (e.estado === "Confirmado" && !e.reconfirme) return true;
  return false;
}

/** Explica qué pasó cuando cayó un emparejamiento y si conservaste o perdiste tu lugar. */
export function explicacionCaida(e: EmparejamientoResponse): {
  titulo: string;
  detalle: string;
  conservasteLugar: boolean;
} {
  const yoFalle =
    e.parteResponsable === "Ambos" ||
    (e.parteResponsable === "Estudiante" && e.lado === "Estudiante") ||
    (e.parteResponsable === "Paciente" && e.lado === "Paciente");

  if (e.motivoCaida === "Rechazado") {
    if (yoFalle) {
      return {
        conservasteLugar: false,
        titulo: "Rechazaste esta propuesta.",
        detalle:
          "Saliste de la cola sin plantón. Si querés volver a esperar en este canal, podés anotarte de nuevo.",
      };
    }
    return {
      conservasteLugar: true,
      titulo: "Volviste a la cola conservando tu lugar.",
      detalle:
        "La otra persona rechazó la propuesta. Conservás tu fecha de ingreso original para el próximo emparejamiento.",
    };
  }

  if (e.motivoCaida === "NoAceptado") {
    if (e.parteResponsable === "Ambos") {
      return {
        conservasteLugar: false,
        titulo: "La propuesta venció y perdiste tu lugar en la cola.",
        detalle:
          "Ninguna de las dos partes aceptó dentro del plazo de 24 horas (se registró un plantón). Para volver a esperar, tenés que anotarte de nuevo.",
      };
    }
    if (yoFalle) {
      return {
        conservasteLugar: false,
        titulo: "La propuesta venció y perdiste tu lugar en la cola.",
        detalle:
          "No llegaste a aceptar dentro del plazo de 24 horas (se registró un plantón). Para volver a esperar, tenés que anotarte de nuevo.",
      };
    }
    return {
      conservasteLugar: true,
      titulo: "Volviste a la cola conservando tu lugar.",
      detalle:
        "La otra persona no aceptó la propuesta a tiempo. Conservás tu fecha de ingreso original para el próximo emparejamiento.",
    };
  }

  if (e.motivoCaida === "NoReconfirmo") {
    if (e.parteResponsable === "Ambos") {
      return {
        conservasteLugar: false,
        titulo: "El turno cayó y perdiste tu lugar en la cola.",
        detalle:
          "Ninguna de las dos partes reconfirmó antes del plazo límite (se registró un plantón). Para volver a esperar, tenés que anotarte de nuevo.",
      };
    }
    if (yoFalle) {
      return {
        conservasteLugar: false,
        titulo: "El turno cayó y perdiste tu lugar en la cola.",
        detalle:
          "No llegaste a reconfirmar antes del plazo límite (se registró un plantón). Para volver a esperar, tenés que anotarte de nuevo.",
      };
    }
    return {
      conservasteLugar: true,
      titulo: "Volviste a la cola conservando tu lugar.",
      detalle:
        "La otra persona no reconfirmó antes del plazo límite y el turno se canceló. Conservás tu fecha de ingreso original para el próximo emparejamiento.",
    };
  }

  if (e.motivoCaida === "Cancelado") {
    if (yoFalle) {
      return {
        conservasteLugar: false,
        titulo: "El turno fue cancelado y perdiste tu lugar en la cola.",
        detalle:
          "Cancelaste el turno confirmado. Para volver a esperar en este canal, tenés que anotarte de nuevo.",
      };
    }
    return {
      conservasteLugar: true,
      titulo: "Volviste a la cola conservando tu lugar.",
      detalle:
        "La otra persona canceló el turno confirmado. Conservás tu fecha de ingreso original para el próximo emparejamiento.",
    };
  }

  return {
    conservasteLugar: !yoFalle,
    titulo: yoFalle
      ? "El emparejamiento cayó y perdiste tu lugar."
      : "Volviste a la cola conservando tu lugar.",
    detalle: "Podés revisar tus esperas activas o volver a anotarte en el canal.",
  };
}

export function esErrorSuspension(mensaje: string | null | undefined): boolean {
  if (!mensaje) return false;
  return mensaje.toLowerCase().includes("suspensión");
}

/** Cuenta regresiva estable (para usar con tabular-nums sin saltos de layout). */
export function formatearCuentaRegresiva(
  destinoIso: string,
  ahoraMs: number,
): { texto: string; vencido: boolean; urgente: boolean } {
  const diffMs = new Date(destinoIso).getTime() - ahoraMs;
  if (Number.isNaN(diffMs) || diffMs <= 0) {
    return { texto: "Plazo vencido", vencido: true, urgente: true };
  }
  const totalMin = Math.ceil(diffMs / 60_000);
  if (totalMin < 60) {
    const mm = String(totalMin).padStart(2, "0");
    return { texto: `Quedan ${mm} min`, vencido: false, urgente: true };
  }
  const totalHoras = Math.floor(totalMin / 60);
  const mins = totalMin % 60;
  if (totalHoras < 24) {
    const hh = String(totalHoras).padStart(2, "0");
    const mm = String(mins).padStart(2, "0");
    return {
      texto: `Quedan ${hh} h ${mm} min`,
      vencido: false,
      urgente: totalHoras < 6,
    };
  }
  const dias = Math.floor(totalHoras / 24);
  const horas = totalHoras % 24;
  const hh = String(horas).padStart(2, "0");
  return {
    texto:
      dias === 1
        ? horas > 0
          ? `Queda 1 día y ${hh} h`
          : "Queda 1 día"
        : horas > 0
          ? `Quedan ${dias} días y ${hh} h`
          : `Quedan ${dias} días`,
    vencido: false,
    urgente: false,
  };
}

/** Antigüedad legible desde la fecha de ingreso en la cola. */
export function antiguedadDesde(fechaIso: string, ahoraMs: number): string {
  const diffMs = ahoraMs - new Date(fechaIso).getTime();
  if (Number.isNaN(diffMs) || diffMs < 60_000) return "recién anotado";
  const mins = Math.floor(diffMs / 60_000);
  if (mins < 60) return `hace ${mins} min`;
  const horas = Math.floor(mins / 60);
  if (horas < 24) return horas === 1 ? "hace 1 hora" : `hace ${horas} horas`;
  const dias = Math.floor(horas / 24);
  return dias === 1 ? "hace 1 día" : `hace ${dias} días`;
}

// --- Helpers de horario y cola -------------------------------------------------

/** Convierte "HH:mm" del input HTML a "HH:mm:ss" (TimeOnly del backend). */
export function aHoraBackend(hhmm: string): string {
  return hhmm.length === 5 ? `${hhmm}:00` : hhmm;
}

/** Formatea "HH:mm:ss" o "HH:mm" a "HH:mm" para mostrar en hora de Argentina. */
export function horaCorta(hhmmss: string): string {
  return hhmmss.slice(0, 5);
}

/** Minutos entre dos horas "HH:mm" o "HH:mm:ss". Devuelve <= 0 si fin <= inicio. */
export function duracionEnMinutos(inicio: string, fin: string): number {
  const [hi, mi] = inicio.split(":").map(Number);
  const [hf, mf] = fin.split(":").map(Number);
  if ([hi, mi, hf, mf].some((n) => Number.isNaN(n))) return 0;
  return hf * 60 + mf - (hi * 60 + mi);
}

/** "2 estudiantes esperando · 0 pacientes" con singular/plural correcto. */
export function resumenEsperaCanal(estudiantes: number, pacientes: number): string {
  const est = `${estudiantes} ${estudiantes === 1 ? "estudiante" : "estudiantes"} esperando`;
  const pac = `${pacientes} ${pacientes === 1 ? "paciente" : "pacientes"}`;
  return `${est} · ${pac}`;
}

/** Explica con claridad qué lado conviene según cuánta gente espera de cada lado. */
export function mensajeConvenienciaCanal(
  estudiantes: number,
  pacientes: number,
): { etiqueta: string; detalle: string; tono: "acento" | "ok" | "neutro" } {
  if (estudiantes > 0 && pacientes === 0) {
    return {
      etiqueta: "Conviene para pacientes",
      detalle: `Hay ${estudiantes} ${estudiantes === 1 ? "estudiante" : "estudiantes"} esperando y ningún paciente en cola: si buscás atenderte, podés emparejar rápido.`,
      tono: "acento",
    };
  }
  if (pacientes > 0 && estudiantes === 0) {
    return {
      etiqueta: "Conviene para estudiantes",
      detalle: `Hay ${pacientes} ${pacientes === 1 ? "paciente" : "pacientes"} esperando y ningún estudiante en cola: si sos estudiante, podés emparejar rápido.`,
      tono: "acento",
    };
  }
  if (estudiantes > pacientes) {
    return {
      etiqueta: "Menos espera para pacientes",
      detalle: `Hay más estudiantes que pacientes esperando (${estudiantes} contra ${pacientes}): si buscás atenderte, tenés prioridad.`,
      tono: "acento",
    };
  }
  if (pacientes > estudiantes) {
    return {
      etiqueta: "Menos espera para estudiantes",
      detalle: `Hay más pacientes que estudiantes esperando (${pacientes} contra ${estudiantes}): si sos estudiante, tenés menos espera.`,
      tono: "acento",
    };
  }
  if (estudiantes > 0 && pacientes > 0) {
    return {
      etiqueta: "Espera pareja",
      detalle: "Hay la misma cantidad esperando de los dos lados: anotate con tus horarios para ver si coincidís.",
      tono: "neutro",
    };
  }
  return {
    etiqueta: "Sin espera todavía",
    detalle: "Todavía no hay nadie en esta cola: si te anotás ahora, quedás primero para emparejar apenas se sume alguien del otro lado.",
    tono: "neutro",
  };
}
