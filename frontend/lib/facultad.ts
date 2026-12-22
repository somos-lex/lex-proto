// Cuentas de facultad (ODO-01). Solo Admin de LEX.
// Espeja UsuarioFacultad*Response/Request del backend.

import { apiFetch } from "./api";

export interface UsuarioFacultad {
  usuarioId: number;
  email: string;
  nombreCompleto: string;
  activo: boolean;
  fechaRegistro: string;
}

export interface UsuarioFacultadCreado {
  usuarioId: number;
  email: string;
  nombreCompleto: string;
  roles: string[];
}

export interface CrearUsuarioFacultadRequest {
  email: string;
  nombreCompleto: string;
  telefono?: string | null;
  passwordInicial: string;
}

export function listarUsuariosFacultad(): Promise<UsuarioFacultad[]> {
  return apiFetch<UsuarioFacultad[]>("/api/admin/facultad/usuarios");
}

export function crearUsuarioFacultad(
  body: CrearUsuarioFacultadRequest,
): Promise<UsuarioFacultadCreado> {
  return apiFetch<UsuarioFacultadCreado>("/api/admin/facultad/usuarios", {
    method: "POST",
    body,
  });
}

export function cambiarActivoUsuarioFacultad(
  id: number,
  activo: boolean,
): Promise<void> {
  return apiFetch<void>(`/api/admin/facultad/usuarios/${id}/activo`, {
    method: "PUT",
    body: { activo },
  });
}