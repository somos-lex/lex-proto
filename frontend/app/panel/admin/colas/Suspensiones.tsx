"use client";

// Sección "Suspensiones": vigentes por defecto (con el interruptor de sanciones
// apagado, acá no debería haber nada: el vacío lo explica), con la opción de ver
// el historial completo y levantar una suspensión antes de tiempo.

import { useEffect, useState } from "react";
import type { CanalResponse } from "@/lib/colas";
import {
  listarSuspensiones,
  levantarSuspension,
  type SuspensionAdmin,
  type SuspensionesPaginadas,
} from "@/lib/colasAdmin";
import { formatFechaHoraCortaAR } from "@/lib/fechas";
import { ApiError } from "@/lib/api";
import { Aviso } from "@/components/ds/Aviso";
import { Boton } from "@/components/Boton";
import { Chip } from "@/components/ds/Chip";
import { Dialogo } from "@/components/ds/Dialogo";
import { Cargando, Esqueleto, Vacio } from "@/components/ds/Estados";
import { Toast } from "@/components/ds/Toast";
import { FiltroCanalUsuario } from "./FiltroCanalUsuario";
import { Paginador } from "./Paginador";
import { Segmentado } from "./Segmentado";

const TAMANO = 20;

export function Suspensiones({ canales }: { canales: CanalResponse[] }) {
  const [soloVigentes, setSoloVigentes] = useState(true);
  const [canalId, setCanalId] = useState<number | undefined>(undefined);
  const [usuarioId, setUsuarioId] = useState<number | undefined>(undefined);
  const [pagina, setPagina] = useState(1);
  const [datos, setDatos] = useState<SuspensionesPaginadas | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);
  const [aLevantar, setALevantar] = useState<SuspensionAdmin | null>(null);
  const [levantando, setLevantando] = useState(false);
  const [toast, setToast] = useState<string | null>(null);

  useEffect(() => {
    let cancelado = false;
    listarSuspensiones({ canalId, usuarioId, soloVigentes, pagina, tamano: TAMANO })
      .then((data) => {
        if (!cancelado) {
          setDatos(data);
          setError(null);
        }
      })
      .catch((err) => {
        if (!cancelado) {
          setError(err instanceof ApiError ? err.message : "No pudimos cargar las suspensiones.");
        }
      })
      .finally(() => {
        if (!cancelado) setLoading(false);
      });
    return () => {
      cancelado = true;
    };
  }, [canalId, usuarioId, soloVigentes, pagina, version]);

  function aplicarFiltros(f: { canalId?: number; usuarioId?: number }) {
    setLoading(true);
    setCanalId(f.canalId);
    setUsuarioId(f.usuarioId);
    setPagina(1);
  }

  function cambiarVigentes(valor: "vigentes" | "todas") {
    setLoading(true);
    setSoloVigentes(valor === "vigentes");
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

  async function confirmarLevantar() {
    if (!aLevantar) return;
    setLevantando(true);
    try {
      await levantarSuspension(aLevantar.id);
      setALevantar(null);
      setToast(`Levantaste la suspensión de ${aLevantar.usuarioNombre} en ${aLevantar.canalNombre}.`);
      setLoading(true);
      setVersion((v) => v + 1);
    } catch (err) {
      setToast(
        err instanceof ApiError ? err.message : "No se pudo levantar la suspensión. Probá de nuevo.",
      );
    } finally {
      setLevantando(false);
    }
  }

  const hayFiltrosExtra = Boolean(canalId || usuarioId);

  return (
    <div className="grid gap-5">
      <div className="flex flex-wrap items-center gap-3">
        <Segmentado
          etiqueta="Qué suspensiones mostrar"
          valor={soloVigentes ? "vigentes" : "todas"}
          onCambiar={cambiarVigentes}
          opciones={[
            { valor: "vigentes", etiqueta: "Vigentes" },
            { valor: "todas", etiqueta: "Todas" },
          ]}
        />
      </div>

      <FiltroCanalUsuario canales={canales} canalId={canalId} usuarioId={usuarioId} onAplicar={aplicarFiltros} />

      {error && (
        <Aviso
          tono="danger"
          titulo="No pudimos cargar las suspensiones"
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
        <Cargando etiqueta="Cargando suspensiones">
          <div className="space-y-3">
            <Esqueleto className="h-16 w-full rounded-card" />
            <Esqueleto className="h-16 w-full rounded-card" />
          </div>
        </Cargando>
      ) : !error && datos ? (
        datos.items.length === 0 ? (
          <Vacio icono="shield" titulo={soloVigentes ? "No hay suspensiones vigentes" : "No hay suspensiones registradas"}>
            {hayFiltrosExtra
              ? "No encontramos suspensiones con estos filtros. Probá limpiarlos."
              : "Las sanciones del Banco de Turnos están apagadas (Colas:SancionesActivas en false, el valor por defecto): los plantones se registran igual, pero no se crean suspensiones nuevas. Esto es lo esperado, no un error."}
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
                      <th scope="col" className="px-5 py-3 text-left font-semibold">Hasta</th>
                      <th scope="col" className="px-5 py-3 text-left font-semibold">Estado</th>
                      <th scope="col" className="px-5 py-3 text-right font-semibold">Acción</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-line">
                    {datos.items.map((s) => (
                      <tr key={s.id}>
                        <td className="px-5 py-3.5">
                          <span className="block font-medium text-ink">{s.usuarioNombre}</span>
                          <span className="block text-[14px] text-ink-2">{s.usuarioEmail}</span>
                        </td>
                        <td className="px-5 py-3.5 text-ink-2">{s.canalNombre}</td>
                        <td className="px-5 py-3.5 text-ink-2 tabular-nums">{formatFechaHoraCortaAR(s.hasta)}</td>
                        <td className="px-5 py-3.5">
                          <EstadoSuspension s={s} />
                        </td>
                        <td className="px-5 py-3.5 text-right">
                          {s.vigente && (
                            <Boton variante="secundario" tamano="sm" onClick={() => setALevantar(s)}>
                              Levantar
                            </Boton>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>

            {/* Tarjetas: hasta 1024 px */}
            <ul className="grid gap-3 lg:hidden">
              {datos.items.map((s) => (
                <li
                  key={s.id}
                  className="rounded-card bg-surface p-4 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none"
                >
                  <div className="flex flex-wrap items-start justify-between gap-2">
                    <div>
                      <p className="font-semibold text-ink">{s.usuarioNombre}</p>
                      <p className="text-[14px] text-ink-2">{s.usuarioEmail}</p>
                    </div>
                    <EstadoSuspension s={s} />
                  </div>
                  <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-2 gap-y-1 text-[14px]">
                    <dt className="text-ink-3">Canal</dt>
                    <dd className="text-ink-2">{s.canalNombre}</dd>
                    <dt className="text-ink-3">Hasta</dt>
                    <dd className="text-ink-2 tabular-nums">{formatFechaHoraCortaAR(s.hasta)}</dd>
                  </dl>
                  {s.vigente && (
                    <Boton variante="secundario" tamano="sm" className="mt-3" onClick={() => setALevantar(s)}>
                      Levantar
                    </Boton>
                  )}
                </li>
              ))}
            </ul>

            <Paginador pagina={datos.pagina} tamano={datos.tamano} total={datos.total} onCambiarPagina={cambiarPagina} />
          </>
        )
      ) : null}

      <Dialogo
        abierto={aLevantar != null}
        onCerrar={() => {
          if (!levantando) setALevantar(null);
        }}
        titulo={aLevantar ? `Levantar la suspensión de ${aLevantar.usuarioNombre}` : ""}
        pie={
          <>
            <Boton variante="secundario" onClick={() => setALevantar(null)} disabled={levantando}>
              Volver
            </Boton>
            <Boton onClick={confirmarLevantar} disabled={levantando}>
              {levantando ? "Levantando…" : "Levantar suspensión"}
            </Boton>
          </>
        }
      >
        {aLevantar && (
          <p>
            {aLevantar.usuarioNombre} va a poder volver a anotarse en{" "}
            <strong className="text-ink">{aLevantar.canalNombre}</strong> de inmediato, en vez de esperar hasta el{" "}
            {formatFechaHoraCortaAR(aLevantar.hasta)}. Queda registrado con tu usuario y la fecha de hoy.
          </p>
        )}
      </Dialogo>

      <Toast mensaje={toast} onCerrar={() => setToast(null)} conLateral />
    </div>
  );
}

function EstadoSuspension({ s }: { s: SuspensionAdmin }) {
  if (s.vigente) return <Chip tono="warn" icono="shield">Vigente</Chip>;
  if (s.levantadaPorNombre) {
    return (
      <Chip tono="ok" icono="check-circle">
        Levantada por {s.levantadaPorNombre}
      </Chip>
    );
  }
  return <Chip tono="neutro" icono="check">Vencida</Chip>;
}
