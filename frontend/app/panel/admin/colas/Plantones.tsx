"use client";

// Sección "Plantones": tabla paginada de faltas registradas en las colas,
// filtrable por canal y usuario. Sin acciones: es solo historial.

import { useEffect, useState } from "react";
import type { CanalResponse } from "@/lib/colas";
import { listarPlantones, etiquetaMotivoPlanton, type PlantonesPaginados } from "@/lib/colasAdmin";
import { formatFechaHoraCortaAR } from "@/lib/fechas";
import { ApiError } from "@/lib/api";
import { Aviso } from "@/components/ds/Aviso";
import { Boton } from "@/components/Boton";
import { Cargando, Esqueleto, Vacio } from "@/components/ds/Estados";
import { FiltroCanalUsuario } from "./FiltroCanalUsuario";
import { Paginador } from "./Paginador";

const TAMANO = 20;

export function Plantones({ canales }: { canales: CanalResponse[] }) {
  const [canalId, setCanalId] = useState<number | undefined>(undefined);
  const [usuarioId, setUsuarioId] = useState<number | undefined>(undefined);
  const [pagina, setPagina] = useState(1);
  const [datos, setDatos] = useState<PlantonesPaginados | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let cancelado = false;
    listarPlantones({ canalId, usuarioId, pagina, tamano: TAMANO })
      .then((data) => {
        if (!cancelado) {
          setDatos(data);
          setError(null);
        }
      })
      .catch((err) => {
        if (!cancelado) {
          setError(err instanceof ApiError ? err.message : "No pudimos cargar los plantones.");
        }
      })
      .finally(() => {
        if (!cancelado) setLoading(false);
      });
    return () => {
      cancelado = true;
    };
  }, [canalId, usuarioId, pagina, version]);

  function aplicarFiltros(f: { canalId?: number; usuarioId?: number }) {
    setLoading(true);
    setCanalId(f.canalId);
    setUsuarioId(f.usuarioId);
    setPagina(1);
  }

  function cambiarPagina(p: number) {
    setLoading(true);
    setPagina(p);
  }

  function reintentar() {
    setLoading(true);
    setVersion((v) => v + 1);
  }

  return (
    <div className="grid gap-5">
      <FiltroCanalUsuario canales={canales} canalId={canalId} usuarioId={usuarioId} onAplicar={aplicarFiltros} />

      {error && (
        <Aviso
          tono="danger"
          titulo="No pudimos cargar los plantones"
          acciones={
            <Boton variante="secundario" onClick={reintentar}>
              Reintentar
            </Boton>
          }
        >
          {error}
        </Aviso>
      )}

      {loading ? (
        <Cargando etiqueta="Cargando plantones">
          <div className="space-y-3">
            <Esqueleto className="h-16 w-full rounded-card" />
            <Esqueleto className="h-16 w-full rounded-card" />
            <Esqueleto className="h-16 w-full rounded-card" />
          </div>
        </Cargando>
      ) : !error && datos ? (
        datos.items.length === 0 ? (
          <Vacio icono="alert" titulo="No hay plantones registrados">
            {canalId || usuarioId
              ? "No encontramos plantones con estos filtros. Probá limpiarlos."
              : "Nadie faltó a un plazo de aceptación, reconfirmación o asistencia en las colas."}
          </Vacio>
        ) : (
          <>
            {/* Tabla: desde 1024 px */}
            <div className="hidden overflow-hidden rounded-card bg-surface shadow-[0_0_0_1px_var(--color-line)] lg:block dark:shadow-none">
              <div className="overflow-x-auto">
                <table className="min-w-full divide-y divide-line text-[15px]">
                  <thead>
                    <tr className="bg-surface-2 text-ink-2">
                      <th scope="col" className="px-5 py-3 text-left font-semibold">Persona</th>
                      <th scope="col" className="px-5 py-3 text-left font-semibold">Canal</th>
                      <th scope="col" className="px-5 py-3 text-left font-semibold">Motivo</th>
                      <th scope="col" className="px-5 py-3 text-left font-semibold">Fecha</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-line">
                    {datos.items.map((p) => (
                      <tr key={p.id}>
                        <td className="px-5 py-3.5">
                          <span className="block font-medium text-ink">{p.usuarioNombre}</span>
                          <span className="block text-[14px] text-ink-2">{p.usuarioEmail}</span>
                        </td>
                        <td className="px-5 py-3.5 text-ink-2">{p.canalNombre}</td>
                        <td className="px-5 py-3.5 text-ink-2">{etiquetaMotivoPlanton(p.motivo)}</td>
                        <td className="px-5 py-3.5 text-ink-2 tabular-nums">{formatFechaHoraCortaAR(p.fecha)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>

            {/* Tarjetas: hasta 1024 px */}
            <ul className="grid gap-3 lg:hidden">
              {datos.items.map((p) => (
                <li
                  key={p.id}
                  className="rounded-card bg-surface p-4 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none"
                >
                  <p className="font-semibold text-ink">{p.usuarioNombre}</p>
                  <p className="text-[14px] text-ink-2">{p.usuarioEmail}</p>
                  <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-2 gap-y-1 text-[14px]">
                    <dt className="text-ink-3">Canal</dt>
                    <dd className="text-ink-2">{p.canalNombre}</dd>
                    <dt className="text-ink-3">Motivo</dt>
                    <dd className="text-ink-2">{etiquetaMotivoPlanton(p.motivo)}</dd>
                    <dt className="text-ink-3">Fecha</dt>
                    <dd className="text-ink-2 tabular-nums">{formatFechaHoraCortaAR(p.fecha)}</dd>
                  </dl>
                </li>
              ))}
            </ul>

            <Paginador pagina={datos.pagina} tamano={datos.tamano} total={datos.total} onCambiarPagina={cambiarPagina} />
          </>
        )
      ) : null}
    </div>
  );
}
