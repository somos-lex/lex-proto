// Clases de diagnóstico de la facultad (FRO-01). Espeja el contrato de ODO-02:
// mismos nombres de campos. Las fechas llegan en ISO 8601 UTC. Los endpoints
// públicos devuelven solo cantidades; el listado de inscriptos trae datos de
// personas y es solo para Admin y AdminFacultad.

import { ApiError, apiFetch } from "./api";

export type EstadoClaseDiagnostico = "Publicada" | "Realizada" | "Cancelada";

export type EstadoInscripcionDiagnostico =
  | "Inscripta"
  | "EnEspera"
  | "Confirmada"
  | "Asistio"
  | "Ausente"
  | "Cancelada";

export interface DiagnosticoResponse {
  id: number;
  carreraId: number;
  carreraNombre: string;
  titulo: string;
  fechaHoraInicio: string; // ISO UTC
  duracionMinutos: number;
  lugar: string;
  indicaciones: string | null;
  cupo: number;
  cupoLibre: number;
  enEspera: number;
  inscripcionDesde: string; // ISO UTC
  inscripcionHasta: string; // ISO UTC
  estado: EstadoClaseDiagnostico;
  inscripcionAbierta: boolean;
}

export interface GuardarDiagnosticoInput {
  carreraId: number;
  titulo: string;
  fechaHoraInicio: string;
  duracionMinutos: number;
  lugar: string;
  indicaciones?: string;
  cupo: number;
  inscripcionDesde: string;
  inscripcionHasta: string;
}

export interface InscriptoClase {
  id: number;
  estado: EstadoInscripcionDiagnostico;
  pacienteNombre: string;
  pacienteDni: string | null;
  telefonoContacto: string | null;
  fechaInscripcion: string; // ISO UTC
}

/** Todas las clases (pasadas, realizadas y canceladas). Solo Admin y AdminFacultad. */
export function listarDiagnosticosFacultad(): Promise<DiagnosticoResponse[]> {
  return apiFetch<DiagnosticoResponse[]>("/api/diagnosticos?incluirTodas=true");
}

export function obtenerDiagnostico(id: number): Promise<DiagnosticoResponse> {
  return apiFetch<DiagnosticoResponse>(`/api/diagnosticos/${id}`);
}

export function publicarDiagnostico(
  input: GuardarDiagnosticoInput
): Promise<DiagnosticoResponse> {
  return apiFetch<DiagnosticoResponse>("/api/diagnosticos", {
    method: "POST",
    body: input,
  });
}

export function editarDiagnostico(
  id: number,
  input: GuardarDiagnosticoInput
): Promise<DiagnosticoResponse> {
  return apiFetch<DiagnosticoResponse>(`/api/diagnosticos/${id}`, {
    method: "PUT",
    body: input,
  });
}

export function cancelarDiagnostico(id: number): Promise<void> {
  return apiFetch<void>(`/api/diagnosticos/${id}/cancelar`, { method: "POST" });
}

export function listarInscriptos(claseId: number): Promise<InscriptoClase[]> {
  return apiFetch<InscriptoClase[]>(
    `/api/diagnosticos/${claseId}/inscripciones`
  );
}

/** `true` pasa a Asistio, `false` a Ausente. Solo después de la hora de inicio; se puede corregir. */
export function marcarAsistencia(
  inscripcionId: number,
  asistio: boolean
): Promise<void> {
  return apiFetch<void>(
    `/api/inscripciones-diagnostico/${inscripcionId}/asistencia`,
    {
      method: "POST",
      body: { asistio },
    }
  );
}

// --- Reglas de la pantalla (puras: reciben "ahora" en ms, así se pueden probar) ---

/** "En curso" no existe en el backend: se calcula con la hora de inicio y la duración. */
export type EstadoVisualClase = EstadoClaseDiagnostico | "EnCurso";

const aMs = (iso: string) => new Date(iso).getTime();

export function yaEmpezo(c: DiagnosticoResponse, ahoraMs: number): boolean {
  return aMs(c.fechaHoraInicio) <= ahoraMs;
}

export function yaTermino(c: DiagnosticoResponse, ahoraMs: number): boolean {
  return aMs(c.fechaHoraInicio) + c.duracionMinutos * 60_000 <= ahoraMs;
}

export function estadoVisualClase(
  c: DiagnosticoResponse,
  ahoraMs: number
): EstadoVisualClase {
  if (
    c.estado === "Publicada" &&
    yaEmpezo(c, ahoraMs) &&
    !yaTermino(c, ahoraMs)
  )
    return "EnCurso";
  return c.estado;
}

export const lugaresOcupados = (c: DiagnosticoResponse): number =>
  c.cupo - c.cupoLibre;

/** Solo se edita una clase publicada que todavía no empezó. */
export const puedeEditarClase = (
  c: DiagnosticoResponse,
  ahoraMs: number
): boolean => c.estado === "Publicada" && !yaEmpezo(c, ahoraMs);

export const puedeMarcarAsistencia = (
  clase: DiagnosticoResponse,
  inscripcion: InscriptoClase,
  ahoraMs: number
): boolean =>
  clase.estado !== "Cancelada" &&
  yaEmpezo(clase, ahoraMs) &&
  ["Confirmada", "Asistio", "Ausente"].includes(inscripcion.estado);

/** Los 400 traen un mensaje en español: va tal cual. El 403 y el 404 sin cuerpo no. */
export function mensajeDeFacultad(err: unknown, porDefecto: string): string {
  if (!(err instanceof ApiError)) return porDefecto;
  if (err.status === 403) return "Tu cuenta no tiene permiso para hacer esto.";
  // Interruptor apagado en el backend: 404 sin cuerpo ("Error 404", ver api.ts).
  if (err.status === 404 && /^Error \d+$/.test(err.message)) {
    return "Esta función todavía no está disponible.";
  }
  return err.message;
}
