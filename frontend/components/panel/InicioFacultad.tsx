"use client";

// Home del panel para AdminFacultad (FRO-01). Misma jerarquía que el v0:
// resumen, próximo encuentro, accesos rápidos y clases recientes, con datos reales.

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { useAuth } from "@/contexts/AuthContext";
import { Boton, clasesBoton } from "@/components/Boton";
import { Aviso } from "@/components/ds/Aviso";
import { Chip, type TonoChip } from "@/components/ds/Chip";
import { Esqueleto, Vacio } from "@/components/ds/Estados";
import { Icono, type NombreIcono } from "@/components/Icono";
import { EncabezadoPagina, Pagina } from "@/components/trabajo/Pagina";
import { listarCanalesAdmin } from "@/lib/canalesAdmin";
import {
  listarDiagnosticosFacultad,
  lugaresOcupados,
  mensajeDeFacultad,
  type DiagnosticoResponse,
} from "@/lib/diagnosticos";
import { formatFechaHoraAR } from "@/lib/practicas";

const ESTADOS: Record<
  DiagnosticoResponse["estado"],
  { etiqueta: string; tono: TonoChip; icono: NombreIcono }
> = {
  Publicada: { etiqueta: "Inscripciones abiertas", tono: "ok", icono: "check-circle" },
  Realizada: { etiqueta: "Realizada", tono: "neutro", icono: "check" },
  Cancelada: { etiqueta: "Cancelada", tono: "neutro", icono: "x" },
};

function Estado({ clase }: { clase: DiagnosticoResponse }) {
  const e = ESTADOS[clase.estado];
  return (
    <Chip tono={e.tono} icono={e.icono}>
      {e.etiqueta}
    </Chip>
  );
}

export function InicioFacultad() {
  const { roles } = useAuth();
  const [clases, setClases] = useState<DiagnosticoResponse[] | null>(null);
  const [cantidadTipos, setCantidadTipos] = useState<number | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    let cancelado = false;
    Promise.all([listarDiagnosticosFacultad(), listarCanalesAdmin()])
      .then(([lista, canales]) => {
        if (cancelado) return;
        setClases(lista);
        setCantidadTipos(canales.filter((c) => c.activo).length);
        setError(null);
      })
      .catch((err) => {
        if (!cancelado) {
          setError(mensajeDeFacultad(err, "No pudimos cargar el resumen de facultad."));
        }
      });
    return () => {
      cancelado = true;
    };
  }, [version]);

  const resumen = useMemo(() => {
    const lista = clases ?? [];
    const activas = lista.filter((c) => c.estado === "Publicada");
    const proxima =
      [...activas].sort(
        (a, b) => Date.parse(a.fechaHoraInicio) - Date.parse(b.fechaHoraInicio),
      )[0] ?? null;
    const recientes = [...lista]
      .sort((a, b) => Date.parse(b.fechaHoraInicio) - Date.parse(a.fechaHoraInicio))
      .slice(0, 3);
    return {
      activas: activas.length,
      inscriptos: lista.reduce((n, c) => n + lugaresOcupados(c) + c.enEspera, 0),
      proxima,
      recientes,
    };
  }, [clases]);

  const cargando = clases === null || cantidadTipos === null;
  const carrera = clases?.[0]?.carreraNombre ?? "Odontología";

  return (
    <Pagina>
      <EncabezadoPagina
        titulo="Panel de Facultad"
        bajada="Un resumen del trabajo y accesos rápidos para gestionar la actividad de la facultad."
        antes={
          <p className="mb-2 text-[11px] font-bold uppercase tracking-[0.14em] text-link">
            Espacio de facultad · {carrera}
          </p>
        }
        acciones={
          <Link href="/panel/facultad" className={clasesBoton()}>
            <Icono nombre="plus" className="size-4" />
            Administrar clases
          </Link>
        }
      />

      {error ? (
        <div className="mt-6">
          <Aviso
            tono="danger"
            titulo="No pudimos cargar el resumen"
            acciones={
              <Boton
                variante="secundario"
                tamano="sm"
                onClick={() => {
                  setClases(null);
                  setCantidadTipos(null);
                  setError(null);
                  setVersion((v) => v + 1);
                }}
              >
                Reintentar
              </Boton>
            }
          >
            {error}
          </Aviso>
        </div>
      ) : cargando ? (
        <div className="mt-8 grid gap-4 sm:grid-cols-3" aria-busy="true">
          <Esqueleto className="h-32 rounded-card" />
          <Esqueleto className="h-32 rounded-card" />
          <Esqueleto className="h-32 rounded-card" />
        </div>
      ) : (
        <>
          <section aria-label="Resumen de facultad" className="mt-8 grid gap-4 sm:grid-cols-3">
            <TarjetaResumen
              titulo="Clases activas"
              valor={resumen.activas}
              pie="Publicadas en el periodo"
              icono="calendar"
            />
            <TarjetaResumen
              titulo="Personas inscriptas"
              valor={resumen.inscriptos}
              pie="En todas las clases"
              icono="users"
            />
            <TarjetaResumen
              titulo="Tipos de clase"
              valor={cantidadTipos ?? 0}
              pie="Plantillas disponibles"
              icono="cap"
            />
          </section>

          <div className="mt-6 grid gap-4 lg:grid-cols-[minmax(0,1.4fr)_minmax(260px,0.8fr)]">
            <section
              aria-labelledby="proximo-encuentro"
              className="rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none"
            >
              <p className="text-[11px] font-bold uppercase tracking-[0.14em] text-link">
                Próximo encuentro
              </p>
              {resumen.proxima ? (
                <>
                  <h2 id="proximo-encuentro" className="mt-2 text-title-2-mobile md:text-title-2">
                    {resumen.proxima.titulo}
                  </h2>
                  <p className="mt-3 flex items-center gap-2 text-[15px] text-ink-2">
                    <Icono nombre="calendar" className="size-4" />
                    {formatFechaHoraAR(resumen.proxima.fechaHoraInicio)}
                  </p>
                  <p className="mt-1 flex items-center gap-2 text-[15px] text-ink-2">
                    <Icono nombre="pin" className="size-4" />
                    {resumen.proxima.lugar}
                  </p>
                  <div className="mt-4">
                    <Link
                      href={`/panel/facultad/${resumen.proxima.id}`}
                      className={clasesBoton({ variante: "secundario", tamano: "sm" })}
                    >
                      Ver detalle
                    </Link>
                  </div>
                </>
              ) : (
                <Vacio icono="calendar" titulo="No hay clases próximas">
                  Publicá una clase para organizar el siguiente encuentro.
                </Vacio>
              )}
            </section>

            <section
              aria-labelledby="accesos-rapidos"
              className="rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none"
            >
              <h2 id="accesos-rapidos" className="text-title-3-mobile md:text-title-3">
                Accesos rápidos
              </h2>
              <div className="mt-4 grid gap-2">
                <Link
                  href="/panel/facultad"
                  className={clasesBoton({ variante: "secundario", className: "w-full justify-start" })}
                >
                  <Icono nombre="calendar" className="size-4" />
                  Administrar clases
                </Link>
                <Link
                  href="/panel/admin/canales"
                  className={clasesBoton({ variante: "secundario", className: "w-full justify-start" })}
                >
                  <Icono nombre="calendar-plus" className="size-4" />
                  Tipos de clase
                </Link>
                {roles.includes("Admin") && (
                  <Link
                    href="/panel/admin/facultad"
                    className={clasesBoton({ variante: "secundario", className: "w-full justify-start" })}
                  >
                    <Icono nombre="users" className="size-4" />
                    Usuarios de facultad
                  </Link>
                )}
              </div>
            </section>
          </div>

          <section aria-labelledby="clases-recientes" className="mt-8">
            <div className="mb-3 flex flex-wrap items-end justify-between gap-3">
              <div>
                <h2 id="clases-recientes" className="text-title-3-mobile md:text-title-3">
                  Clases recientes
                </h2>
                <p className="mt-1 text-[14px] text-ink-2">
                  Accedé rápido a los detalles de cada encuentro.
                </p>
              </div>
              <Link href="/panel/facultad" className="text-[15px] font-medium text-link">
                Ver todas
              </Link>
            </div>

            {resumen.recientes.length === 0 ? (
              <Vacio icono="calendar" titulo="Todavía no hay clases">
                Cuando publiques una, va a aparecer acá.
              </Vacio>
            ) : (
              <ul className="overflow-hidden rounded-card bg-surface shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
                {resumen.recientes.map((c) => (
                  <li key={c.id} className="border-t border-line first:border-t-0">
                    <Link
                      href={`/panel/facultad/${c.id}`}
                      className="flex min-h-14 items-center gap-3 px-4 py-3 hover:bg-surface-2"
                    >
                                            <span className="min-w-0 flex-1">
                        <strong className="block text-[15px] text-ink [overflow-wrap:anywhere] sm:truncate">
                          {c.titulo}
                        </strong>
                        <span className="mt-0.5 block text-[14px] text-ink-2 sm:truncate">
                          {formatFechaHoraAR(c.fechaHoraInicio)} · {c.lugar}
                        </span>
                        <span className="mt-2 block sm:hidden">
                          <Estado clase={c} />
                        </span>
                      </span>
                      <span className="hidden sm:block">
                        <Estado clase={c} />
                      </span>
                      <Icono nombre="chev-r" className="size-4 shrink-0 text-ink-2" />
                    </Link>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </>
      )}
    </Pagina>
  );
}

function TarjetaResumen({
  titulo,
  valor,
  pie,
  icono,
}: {
  titulo: string;
  valor: number;
  pie: string;
  icono: NombreIcono;
}) {
  return (
    <article className="flex min-h-32 flex-col rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
      <p className="text-[14px] text-ink-2">{titulo}</p>
      <p className="mt-2 text-[28px] leading-none font-bold tracking-tight text-ink">{valor}</p>
      <p className="mt-auto flex items-center gap-2 pt-3 text-[14px] text-ink-2">
        <Icono nombre={icono} className="size-4 text-link" />
        {pie}
      </p>
    </article>
  );
}