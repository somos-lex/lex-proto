// Colas del Banco de Turnos: canales de práctica y anotaciones por franjas.
// Espeja CanalDtos, CanalController, EntradaDtos, EntradaController y ColaController del backend.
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
