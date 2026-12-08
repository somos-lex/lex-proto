// Vista de Admin sobre los canales del Banco de Turnos. A diferencia de
// lib/colas.ts (listarCanales, público y sin inactivos), estas funciones exigen
// sesión de Admin y alcanzan también a los canales desactivados. Espeja
// CanalDtos y CanalController del backend.

import { apiFetch } from "./api";
import type { TipoPaciente } from "./pacientes";
import type { CanalResponse } from "./colas";

export type { CanalResponse };

export interface GuardarCanalInput {
  nombre: string;
  tipoPaciente: TipoPaciente;
  duracionMinutos: number;
  requisitosPrevios?: string;
}

export interface CrearCanalInput extends GuardarCanalInput {
  materiaId: number;
}

/** Todos los canales, activos e inactivos, para la bandeja de Admin. */
export function listarCanalesAdmin(): Promise<CanalResponse[]> {
  return apiFetch<CanalResponse[]>("/api/canales?incluirInactivos=true");
}

export function crearCanal(input: CrearCanalInput): Promise<CanalResponse> {
  return apiFetch<CanalResponse>("/api/canales", { method: "POST", body: input });
}

/** La materia no se puede cambiar: ver ActualizarCanalRequest en el backend. */
export function actualizarCanal(id: number, input: GuardarCanalInput): Promise<CanalResponse> {
  return apiFetch<CanalResponse>(`/api/canales/${id}`, { method: "PUT", body: input });
}

export function activarCanal(id: number): Promise<CanalResponse> {
  return apiFetch<CanalResponse>(`/api/canales/${id}/activar`, { method: "POST" });
}

export function desactivarCanal(id: number): Promise<CanalResponse> {
  return apiFetch<CanalResponse>(`/api/canales/${id}/desactivar`, { method: "POST" });
}
