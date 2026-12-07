// Bandeja de admin de colas: plantones, suspensiones y a quién avisar. Espeja
// ColasAdminDtos.cs y ColasAdminController.cs del backend.
//
// Ningún tipo de este archivo lleva precio ni arancel: el módulo no toca dinero.

import { apiFetch } from "./api";

export type MotivoPlanton =
  | "NoAceptoPropuesta"
  | "NoReconfirmo"
  | "CancelacionTardia"
  | "NoAsistio";

export interface PlantonAdmin {
  id: number;
  usuarioId: number;
  usuarioNombre: string;
  usuarioEmail: string;
  canalId: number;
  canalNombre: string;
  motivo: MotivoPlanton;
  emparejamientoId: number;
  fecha: string; // ISO UTC
}

export interface PlantonesPaginados {
  items: PlantonAdmin[];
  total: number;
  pagina: number;
  tamano: number;
}

export interface SuspensionAdmin {
  id: number;
  usuarioId: number;
  usuarioNombre: string;
  usuarioEmail: string;
  canalId: number;
  canalNombre: string;
  fechaCreacion: string; // ISO UTC
  hasta: string; // ISO UTC
  vigente: boolean;
  levantadaPorUsuarioId: number | null;
  levantadaPorNombre: string | null;
  levantadaEn: string | null; // ISO UTC
}

export interface SuspensionesPaginadas {
  items: SuspensionAdmin[];
  total: number;
  pagina: number;
  tamano: number;
}

export interface SuspensionLevantada {
  id: number;
  usuarioId: number;
  usuarioNombre: string;
  canalId: number;
  canalNombre: string;
  fechaCreacion: string;
  hasta: string;
  levantadaPorUsuarioId: number;
  levantadaPorNombre: string;
  levantadaEn: string;
}

export interface PropuestaPorVencer {
  emparejamientoId: number;
  canalId: number;
  canalNombre: string;
  materiaNombre: string;
  fechaHoraPropuesta: string; // ISO UTC
  venceAceptacionEn: string; // ISO UTC
  lugar: string;
  estudianteId: number;
  estudianteNombre: string;
  estudianteEmail: string;
  aceptadoEstudiante: boolean;
  clienteId: number;
  clienteNombre: string;
  clienteEmail: string;
  pacienteNombre: string;
  aceptadoPaciente: boolean;
}

export interface ReconfirmacionProxima {
  emparejamientoId: number;
  practicaClinicaId: number;
  canalId: number;
  canalNombre: string;
  materiaNombre: string;
  fechaHoraPropuesta: string; // ISO UTC
  reconfirmarHasta: string; // ISO UTC
  lugar: string;
  estudianteId: number;
  estudianteNombre: string;
  estudianteEmail: string;
  reconfirmadoEstudiante: boolean;
  clienteId: number;
  clienteNombre: string;
  clienteEmail: string;
  pacienteNombre: string;
  reconfirmadoPaciente: boolean;
}

export interface ColasPorAvisar {
  propuestasPorVencer: PropuestaPorVencer[];
  reconfirmacionesProximas: ReconfirmacionProxima[];
}

// --- Plantones -------------------------------------------------------------

export interface FiltrosPlantones {
  canalId?: number;
  usuarioId?: number;
  pagina?: number;
  tamano?: number;
}

export function listarPlantones(f: FiltrosPlantones = {}): Promise<PlantonesPaginados> {
  const qs = new URLSearchParams();
  if (f.canalId) qs.set("canalId", String(f.canalId));
  if (f.usuarioId) qs.set("usuarioId", String(f.usuarioId));
  qs.set("pagina", String(f.pagina ?? 1));
  qs.set("tamano", String(f.tamano ?? 20));
  return apiFetch<PlantonesPaginados>(`/api/admin/colas/plantones?${qs.toString()}`);
}

const ETIQUETAS_MOTIVO: Record<MotivoPlanton, string> = {
  NoAceptoPropuesta: "No aceptó la propuesta",
  NoReconfirmo: "No reconfirmó",
  CancelacionTardia: "Canceló tarde",
  NoAsistio: "No asistió",
};

export function etiquetaMotivoPlanton(motivo: MotivoPlanton): string {
  return ETIQUETAS_MOTIVO[motivo] ?? motivo;
}

// --- Suspensiones ------------------------------------------------------------

export interface FiltrosSuspensiones {
  canalId?: number;
  usuarioId?: number;
  soloVigentes?: boolean;
  pagina?: number;
  tamano?: number;
}

export function listarSuspensiones(f: FiltrosSuspensiones = {}): Promise<SuspensionesPaginadas> {
  const qs = new URLSearchParams();
  if (f.canalId) qs.set("canalId", String(f.canalId));
  if (f.usuarioId) qs.set("usuarioId", String(f.usuarioId));
  qs.set("soloVigentes", String(f.soloVigentes ?? true));
  qs.set("pagina", String(f.pagina ?? 1));
  qs.set("tamano", String(f.tamano ?? 20));
  return apiFetch<SuspensionesPaginadas>(`/api/admin/colas/suspensiones?${qs.toString()}`);
}

export function levantarSuspension(id: number): Promise<SuspensionLevantada> {
  return apiFetch<SuspensionLevantada>(`/api/admin/suspensiones/${id}/levantar`, {
    method: "POST",
  });
}

// --- A quién avisar ----------------------------------------------------------

export const VENTANAS_POR_AVISAR = [12, 24, 48, 72] as const;
export type VentanaPorAvisar = (typeof VENTANAS_POR_AVISAR)[number];

export function listarPorAvisar(horas: number): Promise<ColasPorAvisar> {
  return apiFetch<ColasPorAvisar>(`/api/admin/colas/por-avisar?horas=${horas}`);
}

/** Emails de quien todavía no respondió una propuesta por vencer. */
export function emailsFaltantesPropuesta(p: PropuestaPorVencer): string[] {
  const emails: string[] = [];
  if (!p.aceptadoEstudiante) emails.push(p.estudianteEmail);
  if (!p.aceptadoPaciente) emails.push(p.clienteEmail);
  return emails;
}

/** Emails de quien todavía no reconfirmó. */
export function emailsFaltantesReconfirmacion(r: ReconfirmacionProxima): string[] {
  const emails: string[] = [];
  if (!r.reconfirmadoEstudiante) emails.push(r.estudianteEmail);
  if (!r.reconfirmadoPaciente) emails.push(r.clienteEmail);
  return emails;
}

/** Quiénes todavía no respondieron, para mostrar ("Estudiante: Sofía Benítez"). */
export function pendientesDePropuesta(p: PropuestaPorVencer): string[] {
  const pendientes: string[] = [];
  if (!p.aceptadoEstudiante) pendientes.push(`Estudiante: ${p.estudianteNombre} (${p.estudianteEmail})`);
  if (!p.aceptadoPaciente) pendientes.push(`Paciente: ${p.pacienteNombre}, de ${p.clienteNombre} (${p.clienteEmail})`);
  return pendientes;
}

export function pendientesDeReconfirmacion(r: ReconfirmacionProxima): string[] {
  const pendientes: string[] = [];
  if (!r.reconfirmadoEstudiante) pendientes.push(`Estudiante: ${r.estudianteNombre} (${r.estudianteEmail})`);
  if (!r.reconfirmadoPaciente) pendientes.push(`Paciente: ${r.pacienteNombre}, de ${r.clienteNombre} (${r.clienteEmail})`);
  return pendientes;
}
