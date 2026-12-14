"use client";

// Canales del Banco de Turnos (Admin y AdminFacultad): listado con los dos conteos de
// espera, alta, edición y activar/desactivar. Los horarios del período, el
// cupo por sesión y suspender una sesión son del intento anterior y no
// existen en este backend: quedan fuera de alcance (ver README_COLAS.md).

import { useEffect, useMemo, useState } from "react";
import {
  activarCanal,
  desactivarCanal,
  listarCanalesAdmin,
  type CanalResponse,
} from "@/lib/canalesAdmin";
import { resumenEsperaCanal } from "@/lib/colas";
import { ApiError } from "@/lib/api";
import { RequireRole } from "@/components/RequireRole";
import { Boton } from "@/components/Boton";
import { Chip } from "@/components/ds/Chip";
import { Dialogo } from "@/components/ds/Dialogo";
import { Aviso } from "@/components/ds/Aviso";
import { Cargando, Esqueleto, Vacio } from "@/components/ds/Estados";
import { Toast } from "@/components/ds/Toast";
import { Field, Select } from "@/components/ui";
import { EncabezadoPagina, Pagina } from "@/components/trabajo/Pagina";
import { CanalForm } from "./CanalForm";

type FiltroEstado = "todos" | "activos" | "inactivos";
type Sheet = "nuevo" | CanalResponse | null;

export default function AdminCanalesPage() {
  return (
    <RequireRole roles={["Admin", "AdminFacultad"]}>
      <AdminCanales />
    </RequireRole>
  );
}

function ordenCanal(a: CanalResponse, b: CanalResponse): number {
  return (
    a.carreraNombre.localeCompare(b.carreraNombre) ||
    a.materiaNombre.localeCompare(b.materiaNombre) ||
    a.nombre.localeCompare(b.nombre)
  );
}

function AdminCanales() {
  const [canales, setCanales] = useState<CanalResponse[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  const [filtroCarrera, setFiltroCarrera] = useState<number | "todas">("todas");
  const [filtroEstado, setFiltroEstado] = useState<FiltroEstado>("todos");

  const [sheet, setSheet] = useState<Sheet>(null);
  const [aDesactivar, setADesactivar] = useState<CanalResponse | null>(null);
  const [desactivando, setDesactivando] = useState(false);
  const [accionError, setAccionError] = useState<string | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  useEffect(() => {
    let cancelado = false;
    listarCanalesAdmin()
      .then((data) => {
        if (!cancelado) {
          setCanales(data);
          setError(null);
        }
      })
      .catch((err) => {
        if (!cancelado)
          setError(err instanceof ApiError ? err.message : "No pudimos cargar los canales.");
      });
    return () => {
      cancelado = true;
    };
  }, [version]);

  function recargar() {
    setCanales(null);
    setError(null);
    setVersion((v) => v + 1);
  }

  const carreras = useMemo(() => {
    const vistas = new Map<number, string>();
    for (const c of canales ?? []) vistas.set(c.carreraId, c.carreraNombre);
    return [...vistas.entries()].sort((a, b) => a[1].localeCompare(b[1]));
  }, [canales]);

  const filtrados = (canales ?? []).filter((c) => {
    if (filtroCarrera !== "todas" && c.carreraId !== filtroCarrera) return false;
    if (filtroEstado === "activos" && !c.activo) return false;
    if (filtroEstado === "inactivos" && c.activo) return false;
    return true;
  });

  const hayFiltros = filtroCarrera !== "todas" || filtroEstado !== "todos";

  function limpiarFiltros() {
    setFiltroCarrera("todas");
    setFiltroEstado("todos");
  }

  function reemplazar(actualizado: CanalResponse) {
    setCanales((actuales) => {
      const lista = actuales ?? [];
      const existe = lista.some((c) => c.id === actualizado.id);
      const siguiente = existe
        ? lista.map((c) => (c.id === actualizado.id ? actualizado : c))
        : [...lista, actualizado];
      return siguiente.sort(ordenCanal);
    });
  }

  function onGuardado(canal: CanalResponse) {
    const esNuevo = sheet === "nuevo";
    reemplazar(canal);
    setSheet(null);
    setToast(esNuevo ? `Se creó el canal "${canal.nombre}".` : `Se guardaron los cambios de "${canal.nombre}".`);
  }

  async function activar(canal: CanalResponse) {
    setAccionError(null);
    try {
      const actualizado = await activarCanal(canal.id);
      reemplazar(actualizado);
      setToast(`Se activó el canal "${canal.nombre}".`);
    } catch (err) {
      setAccionError(err instanceof ApiError ? err.message : "No pudimos activar el canal. Probá de nuevo.");
    }
  }

  async function confirmarDesactivar() {
    if (!aDesactivar) return;
    setDesactivando(true);
    setAccionError(null);
    try {
      const actualizado = await desactivarCanal(aDesactivar.id);
      reemplazar(actualizado);
      setToast(`Se desactivó el canal "${aDesactivar.nombre}".`);
      setADesactivar(null);
    } catch (err) {
      setAccionError(err instanceof ApiError ? err.message : "No pudimos desactivar el canal. Probá de nuevo.");
    } finally {
      setDesactivando(false);
    }
  }

  return (
    <Pagina>
      <EncabezadoPagina
        titulo="Canales del Banco de Turnos"
        bajada="Un canal junta la cola de estudiantes y la de pacientes de una materia. Creá, editá y activá o desactivá los canales desde aquí."
        acciones={<Boton onClick={() => setSheet("nuevo")}>Nuevo canal</Boton>}
      />

      <div className="mt-6 flex flex-wrap gap-3">
        <div className="w-[200px]">
          <Field label="Carrera" htmlFor="filtro-carrera">
            <Select
              id="filtro-carrera"
              value={filtroCarrera}
              onChange={(e) => setFiltroCarrera(e.target.value === "todas" ? "todas" : Number(e.target.value))}
            >
              <option value="todas">Todas las carreras</option>
              {carreras.map(([id, nombre]) => (
                <option key={id} value={id}>
                  {nombre}
                </option>
              ))}
            </Select>
          </Field>
        </div>
        <div className="w-[160px]">
          <Field label="Estado" htmlFor="filtro-estado">
            <Select
              id="filtro-estado"
              value={filtroEstado}
              onChange={(e) => setFiltroEstado(e.target.value as FiltroEstado)}
            >
              <option value="todos">Todos</option>
              <option value="activos">Activos</option>
              <option value="inactivos">Inactivos</option>
            </Select>
          </Field>
        </div>
      </div>

      {error && (
        <div className="mt-6">
          <Aviso
            tono="danger"
            titulo="No pudimos cargar los canales"
            acciones={
              <Boton variante="secundario" onClick={recargar}>
                Reintentar
              </Boton>
            }
          >
            {error}
          </Aviso>
        </div>
      )}

      {accionError && (
        <div className="mt-6">
          <Aviso tono="danger" titulo="No se pudo completar la acción">
            {accionError}
          </Aviso>
        </div>
      )}

      <div className="mt-8">
        {canales === null ? (
          <Cargando etiqueta="Cargando canales">
            <div className="space-y-4">
              <EsqueletoCanal />
              <EsqueletoCanal />
              <EsqueletoCanal />
            </div>
          </Cargando>
        ) : canales.length === 0 ? (
          <Vacio
            icono="compass"
            titulo="Todavía no hay canales"
            acciones={<Boton onClick={() => setSheet("nuevo")}>Crear el primero</Boton>}
          >
            Un canal junta la cola de estudiantes y la de pacientes para una materia del Banco de Turnos.
          </Vacio>
        ) : filtrados.length === 0 ? (
          <Vacio
            icono="filter"
            titulo="No hay canales con estos filtros"
            acciones={
              hayFiltros ? (
                <Boton variante="secundario" onClick={limpiarFiltros}>
                  Limpiar filtros
                </Boton>
              ) : undefined
            }
          >
            Probá con otra carrera o con otro estado.
          </Vacio>
        ) : (
          <ul className="space-y-4">
            {filtrados.map((c) => (
              <TarjetaCanal
                key={c.id}
                canal={c}
                onEditar={() => setSheet(c)}
                onActivar={() => activar(c)}
                onDesactivar={() => setADesactivar(c)}
              />
            ))}
          </ul>
        )}
      </div>

      {sheet && (
        <CanalForm
          key={sheet === "nuevo" ? "nuevo" : sheet.id}
          canal={sheet === "nuevo" ? undefined : sheet}
          onCerrar={() => setSheet(null)}
          onGuardado={onGuardado}
        />
      )}

      <Dialogo
        abierto={aDesactivar !== null}
        onCerrar={() => {
          if (!desactivando) setADesactivar(null);
        }}
        titulo={aDesactivar ? `Desactivar "${aDesactivar.nombre}"` : ""}
        pie={
          <>
            <Boton
              variante="secundario"
              onClick={() => setADesactivar(null)}
              disabled={desactivando}
            >
              Cancelar
            </Boton>
            <Boton variante="peligro" onClick={confirmarDesactivar} disabled={desactivando}>
              {desactivando ? "Desactivando…" : "Desactivar canal"}
            </Boton>
          </>
        }
      >
        <p>
          El canal deja de verse en el catálogo público y no admite anotaciones nuevas. Las personas
          que ya están esperando en sus colas siguen su curso: no se cancela nada.
        </p>
      </Dialogo>

      <Toast mensaje={toast} onCerrar={() => setToast(null)} conLateral />
    </Pagina>
  );
}

function TarjetaCanal({
  canal,
  onEditar,
  onActivar,
  onDesactivar,
}: {
  canal: CanalResponse;
  onEditar: () => void;
  onActivar: () => void;
  onDesactivar: () => void;
}) {
  return (
    <li className="flex flex-wrap items-start justify-between gap-4 rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
      <div className="min-w-0">
        <div className="flex flex-wrap items-center gap-2">
          <h2 className="text-base font-semibold text-ink sm:text-[17px]">{canal.nombre}</h2>
          <Chip tono={canal.activo ? "ok" : "neutro"} icono={canal.activo ? "check-circle" : "x"}>
            {canal.activo ? "Activo" : "Inactivo"}
          </Chip>
        </div>
        <p className="mt-1 text-[14px] text-ink-2">
          {canal.materiaNombre} · {canal.carreraNombre}
        </p>
        <p className="mt-2 text-[15px] text-ink">
          {canal.tipoPaciente === "Animal" ? "Mascotas" : "Personas"} · {canal.duracionMinutos} min
        </p>
        <p className="mt-1 text-[15px] font-medium text-ink">
          {resumenEsperaCanal(canal.estudiantesEsperando, canal.pacientesEsperando)}
        </p>
      </div>

      <div className="flex flex-wrap gap-2">
        <Boton variante="secundario" onClick={onEditar}>
          Editar
        </Boton>
        {canal.activo ? (
          <Boton variante="peligro" onClick={onDesactivar}>
            Desactivar
          </Boton>
        ) : (
          <Boton onClick={onActivar}>Activar</Boton>
        )}
      </div>
    </li>
  );
}

function EsqueletoCanal() {
  return (
    <div
      aria-hidden="true"
      className="rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none"
    >
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="space-y-2">
          <Esqueleto className="h-5 w-48" />
          <Esqueleto className="h-4 w-36" />
          <Esqueleto className="h-4 w-28" />
          <Esqueleto className="h-4 w-40" />
        </div>
        <div className="flex gap-2">
          <Esqueleto className="h-11 w-20 rounded-button" />
          <Esqueleto className="h-11 w-24 rounded-button" />
        </div>
      </div>
    </div>
  );
}
