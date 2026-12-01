"use client";

// Cosas donde le toca actuar a la persona: trabajos pendientes + propuestas del
// Banco de Turnos por aceptar o reconfirmar. Lo usan el contador del botón
// "Menú", el cajón, el lateral y la barra inferior del panel, además del Inicio.
// Una sola carga compartida de /api/trabajos/mios y /api/emparejamientos/mios.
//
// Regla trabajos (espeja lib/transicionesTrabajo.ts): Pendiente y Aceptado le
// tocan al estudiante del trabajo (aceptar, iniciar); Entregado, al cliente (completar).
// Regla emparejamientos (espeja EmparejamientoService): PendienteAceptacion sin
// `acepte` o Confirmado sin `reconfirme`.

import { useEffect, useSyncExternalStore } from "react";
import { useAuth } from "@/contexts/AuthContext";
import {
  listarMisEmparejamientos,
  teTocaEmparejamiento,
  type EmparejamientoResponse,
} from "@/lib/colas";
import { listarMisTrabajos, type TrabajoResponse } from "@/lib/trabajos";

export function teToca(trabajo: TrabajoResponse, usuarioId: number): boolean {
  if (trabajo.estudianteId === usuarioId && (trabajo.estado === "Pendiente" || trabajo.estado === "Aceptado")) return true;
  if (trabajo.clienteId === usuarioId && trabajo.estado === "Entregado") return true;
  return false;
}

interface EstadoPendientes {
  usuarioId: number | null;
  cargando: boolean;
  error: boolean;
  errorEmparejamientos: boolean;
  trabajos: TrabajoResponse[];
  emparejamientos: EmparejamientoResponse[];
}

const VACIO: EstadoPendientes = {
  usuarioId: null,
  cargando: false,
  error: false,
  errorEmparejamientos: false,
  trabajos: [],
  emparejamientos: [],
};
let estado: EstadoPendientes = VACIO;
let enVuelo: Promise<void> | null = null;
let cargadoEn = 0;
const oyentes = new Set<() => void>();

function publicar(nuevo: EstadoPendientes) {
  estado = nuevo;
  oyentes.forEach((o) => o());
}

/** Carga (o recarga) trabajos y emparejamientos del usuario. Deduplica llamadas
 *  simultáneas y no repite si se cargó hace menos de 30 s, salvo `forzar`. */
export function cargarPendientes(usuarioId: number, forzar = false): Promise<void> {
  const mismo = estado.usuarioId === usuarioId;
  if (mismo && enVuelo) return enVuelo;
  if (mismo && !forzar && !estado.error && !estado.errorEmparejamientos && Date.now() - cargadoEn < 30_000) {
    return Promise.resolve();
  }
  publicar({
    ...(mismo ? estado : VACIO),
    usuarioId,
    cargando: true,
    error: false,
    errorEmparejamientos: false,
  });
  enVuelo = Promise.allSettled([listarMisTrabajos(), listarMisEmparejamientos()])
    .then(([resTrabajos, resEmp]) => {
      if (estado.usuarioId !== usuarioId) return;
      const errorTrabajos = resTrabajos.status === "rejected";
      const errorEmp = resEmp.status === "rejected";
      if (!errorTrabajos && !errorEmp) cargadoEn = Date.now();
      publicar({
        usuarioId,
        cargando: false,
        error: errorTrabajos,
        errorEmparejamientos: errorEmp,
        trabajos: resTrabajos.status === "fulfilled" ? resTrabajos.value : estado.trabajos,
        emparejamientos: resEmp.status === "fulfilled" ? resEmp.value : estado.emparejamientos,
      });
    })
    .finally(() => {
      enVuelo = null;
    });
  return enVuelo;
}

function suscribir(o: () => void) {
  oyentes.add(o);
  return () => oyentes.delete(o);
}

/** Acciones pendientes del usuario (trabajos + propuestas/reconfirmaciones de colas). */
export function usePendientes() {
  const { user, roles } = useAuth();
  // Trabajos y colas son solo para clientes y estudiantes (agencia y admin no tienen).
  const tienePendientes = roles.includes("Cliente") || roles.includes("Estudiante");
  const usuarioId = tienePendientes ? (user?.usuarioId ?? null) : null;
  const s = useSyncExternalStore(suscribir, () => estado, () => VACIO);

  useEffect(() => {
    if (usuarioId === null) {
      if (estado.usuarioId !== null) publicar(VACIO);
      return;
    }
    void cargarPendientes(usuarioId);
  }, [usuarioId]);

  const propios = s.usuarioId === usuarioId ? s.trabajos : [];
  const emparejamientos = s.usuarioId === usuarioId ? s.emparejamientos : [];
  const pendientes = usuarioId === null ? [] : propios.filter((t) => teToca(t, usuarioId));
  const comoEstudiante = pendientes.filter((t) => t.estudianteId === usuarioId);
  const comoCliente = pendientes.filter((t) => t.clienteId === usuarioId);
  const emparejamientosPendientes =
    usuarioId === null ? [] : emparejamientos.filter(teTocaEmparejamiento);

  return {
    total: pendientes.length + emparejamientosPendientes.length,
    pendientes,
    comoEstudiante,
    comoCliente,
    enEspera: emparejamientosPendientes.length,
    emparejamientos,
    emparejamientosPendientes,
    /** Todos los trabajos del usuario (para quien ya los necesite: evita otra llamada). */
    trabajos: propios,
    // En el primer render el efecto todavía no corrió: si hay usuario y el store
    // no es suyo, cuenta como cargando (no como "sin pendientes").
    cargando: usuarioId !== null && (s.usuarioId !== usuarioId || s.cargando),
    error: s.error,
    errorEmparejamientos: s.errorEmparejamientos,
    recargar: () => (usuarioId === null ? Promise.resolve() : cargarPendientes(usuarioId, true)),
  };
}
