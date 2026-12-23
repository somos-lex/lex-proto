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

  export type MotivoCancelacionDiagnostico =
  | "PorElPaciente"
  | "NoConfirmo"
  | "ClaseCancelada";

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

/** Inscripción propia del cliente (FRO-02). El backend devuelve siempre los campos de confirmación;
 *  posicionEnEspera solo tiene valor en EnEspera; motivoCancelacion solo en Cancelada. */
export interface InscripcionDiagnosticoResponse {
  id: number;
  claseId: number;
  claseTitulo: string;
  fechaHoraInicio: string; // ISO UTC
  lugar: string;
  pacienteId: number;
  pacienteNombre: string;
  estado: EstadoInscripcionDiagnostico;
  puedeConfirmarDesde: string; // ISO UTC, nunca null
  puedeConfirmarHasta: string; // ISO UTC, nunca null
  posicionEnEspera: number | null; // número solo en EnEspera
  motivoCancelacion: MotivoCancelacionDiagnostico | null; // solo en Cancelada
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

// --- Lado cliente (FRO-02) ---

/** Clases publicadas y futuras para anotarse. */
export function listarDiagnosticosPublicos(
  carreraId?: number
): Promise<DiagnosticoResponse[]> {
  const qs = carreraId ? `?carreraId=${carreraId}` : "";
  return apiFetch<DiagnosticoResponse[]>(`/api/diagnosticos${qs}`);
}

/** Anota un paciente propio (persona) a una clase. Si no hay lugar, queda en espera. */
export function inscribirPacienteEnDiagnostico(
  claseId: number,
  pacienteId: number
): Promise<InscripcionDiagnosticoResponse> {
  return apiFetch<InscripcionDiagnosticoResponse>(
    `/api/diagnosticos/${claseId}/inscripciones`,
    {
      method: "POST",
      body: { pacienteId },
    }
  );
}

/** Mis inscripciones (incluye pasadas y canceladas). */
export function listarMisInscripcionesDiagnostico(): Promise<
  InscripcionDiagnosticoResponse[]
> {
  return apiFetch<InscripcionDiagnosticoResponse[]>(
    "/api/inscripciones-diagnostico/mias"
  );
}

/** Confirma la asistencia dentro de la ventana. 200 con la inscripción actualizada (idempotente). */
export function confirmarInscripcionDiagnostico(
  inscripcionId: number
): Promise<InscripcionDiagnosticoResponse> {
  return apiFetch<InscripcionDiagnosticoResponse>(
    `/api/inscripciones-diagnostico/${inscripcionId}/confirmar`,
    { method: "POST" }
  );
}

/** Cancela la inscripción propia. 204. */
export function cancelarInscripcionDiagnostico(
  inscripcionId: number
): Promise<void> {
  return apiFetch<void>(`/api/inscripciones-diagnostico/${inscripcionId}`, {
    method: "DELETE",
  });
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
// --- Helpers lado cliente (FRO-02) ---

export type AperturaClase = "Abierta" | "AbreEl" | "Cerrada";

/** Estado de apertura para el listado público. */
export function estadoAperturaClase(
  c: DiagnosticoResponse,
  ahoraMs: number
): AperturaClase {
  if (c.estado !== "Publicada") return "Cerrada";
  if (c.inscripcionAbierta) return "Abierta";
  return ahoraMs < aMs(c.inscripcionDesde) ? "AbreEl" : "Cerrada";
}

const MESES = [
  "enero",
  "febrero",
  "marzo",
  "abril",
  "mayo",
  "junio",
  "julio",
  "agosto",
  "septiembre",
  "octubre",
  "noviembre",
  "diciembre",
];

function fechaLargaAR(iso: string): string {
  // Fecha de calendario en Argentina (UTC-3), sin depender del timezone del navegador.
  const d = new Date(new Date(iso).getTime() - 3 * 60 * 60 * 1000);
  return `${d.getUTCDate()} de ${MESES[d.getUTCMonth()]}`;
}

/** Texto visible de apertura para la tarjeta/listado. */
export function textoAperturaClase(
  c: DiagnosticoResponse,
  ahoraMs: number
): string {
  const apertura = estadoAperturaClase(c, ahoraMs);
  if (apertura === "Abierta") return "Abierta";
  if (apertura === "AbreEl") return `Abre el ${fechaLargaAR(c.inscripcionDesde)}`;
  return "Cerrada";
}

/** Solo se confirma cuando está Inscripta y dentro de la ventana (72h a 24h antes). */
export function puedeConfirmarInscripcion(
  i: InscripcionDiagnosticoResponse,
  ahoraMs: number
): boolean {
  if (i.estado !== "Inscripta") return false;
  const desde = aMs(i.puedeConfirmarDesde);
  const hasta = aMs(i.puedeConfirmarHasta);
  return ahoraMs >= desde && ahoraMs <= hasta;
}

/** Se puede cancelar en Inscripta/EnEspera/Confirmada, antes del inicio. */
export function puedeCancelarInscripcion(
  i: InscripcionDiagnosticoResponse,
  ahoraMs: number
): boolean {
  return (
    ["Inscripta", "EnEspera", "Confirmada"].includes(i.estado) &&
    ahoraMs < aMs(i.fechaHoraInicio)
  );
}

export function etiquetaEstadoInscripcion(
  i: InscripcionDiagnosticoResponse
): string {
  switch (i.estado) {
    case "Inscripta":
      return "Anotado";
    case "EnEspera":
      return i.posicionEnEspera != null
        ? `En lista de espera, lugar ${i.posicionEnEspera}`
        : "En lista de espera";
    case "Confirmada":
      return "Confirmaste tu asistencia";
    case "Asistio":
      return "Asististe";
    case "Ausente":
      return "Faltó";
    case "Cancelada":
      return "Cancelada";
  }
}

/** Cuenta regresiva simple hasta el límite de confirmación (para UI). */
export function textoCuentaRegresivaConfirmacion(
  i: InscripcionDiagnosticoResponse,
  ahoraMs: number
): string | null {
  if (!puedeConfirmarInscripcion(i, ahoraMs)) return null;
  const ms = aMs(i.puedeConfirmarHasta) - ahoraMs;
  if (ms <= 0) return null;
  const totalMin = Math.floor(ms / 60_000);
  const horas = Math.floor(totalMin / 60);
  const min = totalMin % 60;
  if (horas >= 24) {
    const dias = Math.floor(horas / 24);
    const horasResto = horas % 24;
    return `Te quedan ${dias} d ${horasResto} h para confirmar`;
  }
  if (horas > 0) return `Te quedan ${horas} h ${min} min para confirmar`;
  return `Te quedan ${min} min para confirmar`;
}