"use client";

// Clases de diagnóstico de la facultad (Admin y AdminFacultad): lista con sus lugares y su
// lista de espera, publicar, editar (solo antes de que empiece) y cancelar con confirmación.
// El detalle con los inscriptos y la asistencia es la pieza siguiente (/panel/facultad/[id]).

import { useEffect, useMemo, useState } from "react";
import { RequireRole } from "@/components/RequireRole";
import { Boton, clasesBoton } from "@/components/Boton";
import { Chip, type TonoChip } from "@/components/ds/Chip";
import { Dialogo } from "@/components/ds/Dialogo";
import { Aviso } from "@/components/ds/Aviso";
import { Cargando, Esqueleto, Vacio } from "@/components/ds/Estados";
import { Toast } from "@/components/ds/Toast";
import type { NombreIcono } from "@/components/Icono";
import { EncabezadoPagina, Pagina } from "@/components/trabajo/Pagina";
import Link from "next/link";
import {
  cancelarDiagnostico,
  estadoVisualClase,
  listarDiagnosticosFacultad,
  lugaresOcupados,
  mensajeDeFacultad,
  puedeEditarClase,
  yaEmpezo,
  yaTermino,
  type DiagnosticoResponse,
  type EstadoVisualClase,
} from "@/lib/diagnosticos";
import { formatFechaHoraAR } from "@/lib/practicas";
import { useAhora } from "@/lib/useAhora";
import { ClaseForm } from "./ClaseForm";

type Sheet = "nueva" | DiagnosticoResponse | null;

const ESTADOS: Record<EstadoVisualClase, { etiqueta: string; tono: TonoChip; icono: NombreIcono }> = {
  Publicada: { etiqueta: "Publicada", tono: "ok", icono: "check-circle" },
  EnCurso: { etiqueta: "En curso", tono: "acento", icono: "clock" },
  Realizada: { etiqueta: "Realizada", tono: "neutro", icono: "check" },
  Cancelada: { etiqueta: "Cancelada", tono: "neutro", icono: "x" },
};

const ESTADOS_PERSISTIDOS: Record<DiagnosticoResponse["estado"], { etiqueta: string; tono: TonoChip; icono: NombreIcono }> = {
  Publicada: ESTADOS.Publicada,
  Realizada: ESTADOS.Realizada,
  Cancelada: ESTADOS.Cancelada,
};

export default function FacultadClasesPage() {
  return (
    <RequireRole roles={["Admin", "AdminFacultad"]}>
      <FacultadClases />
    </RequireRole>
  );
}

function FacultadClases() {
  // "Ahora" real para reglas de tiempo. Mientras es null (SSR/hidratación) no se habilitan
  // acciones dependientes del tiempo ni se calcula estado/orden temporal con hora ficticia.
  const ahora = useAhora();

  const [clases, setClases] = useState<DiagnosticoResponse[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  const [sheet, setSheet] = useState<Sheet>(null);
  const [aCancelar, setACancelar] = useState<DiagnosticoResponse | null>(null);
  const [cancelando, setCancelando] = useState(false);
  const [errorCancelar, setErrorCancelar] = useState<string | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  useEffect(() => {
    let cancelado = false;
    listarDiagnosticosFacultad()
      .then((data) => {
        if (!cancelado) {
          setClases(data);
          setError(null);
        }
      })
      .catch((err) => {
        if (!cancelado) setError(mensajeDeFacultad(err, "No pudimos cargar las clases."));
      });
    return () => {
      cancelado = true;
    };
  }, [version]);

  /** Vuelve a pedir la lista sin vaciarla: se ve lo anterior hasta que llegue lo nuevo. */
  function recargar() {
    setVersion((v) => v + 1);
  }

  function reintentar() {
    setClases(null);
    setError(null);
    setVersion((v) => v + 1);
  }

  // Con hora real: vigentes primero (la más próxima arriba), luego pasadas/canceladas (más reciente arriba).
  // Sin hora (aún no hidrata): orden estable por fecha desc, sin inventar vigencia.
  const ordenadas = useMemo(() => {
    const inicio = (c: DiagnosticoResponse) => Date.parse(c.fechaHoraInicio);
    if (ahora === null) {
      return [...(clases ?? [])].sort((a, b) => inicio(b) - inicio(a) || b.id - a.id);
    }
    const vigente = (c: DiagnosticoResponse) => c.estado === "Publicada" && !yaTermino(c, ahora);
    return [...(clases ?? [])].sort((a, b) => {
      const va = vigente(a);
      if (va !== vigente(b)) return va ? -1 : 1;
      return va ? inicio(a) - inicio(b) : inicio(b) - inicio(a);
    });
  }, [clases, ahora]);

  function onGuardada(clase: DiagnosticoResponse) {
    const esNueva = sheet === "nueva";
    setSheet(null);
    setToast(
      esNueva
        ? `Se publicó la clase "${clase.titulo}".`
        : `Se guardaron los cambios de "${clase.titulo}".`,
    );
    recargar();
  }

  function pedirCancelar(clase: DiagnosticoResponse) {
    setErrorCancelar(null);
    setACancelar(clase);
  }

  async function confirmarCancelar() {
    if (!aCancelar) return;
    setCancelando(true);
    setErrorCancelar(null);
    try {
      await cancelarDiagnostico(aCancelar.id);
      setToast(`Se canceló la clase "${aCancelar.titulo}".`);
      setACancelar(null);
      recargar();
    } catch (err) {
      setErrorCancelar(mensajeDeFacultad(err, "No pudimos cancelar la clase. Probá de nuevo."));
    } finally {
      setCancelando(false);
    }
  }

  const inscriptosDeLaClase = aCancelar ? lugaresOcupados(aCancelar) : 0;
  const enEsperaDeLaClase = aCancelar?.enEspera ?? 0;

  return (
    <Pagina>
      <EncabezadoPagina
        titulo="Clases de diagnóstico"
        bajada="Publicá las clases de la facultad, mirá cuántos lugares se ocuparon y editá o cancelá las que todavía no empezaron."
        acciones={<Boton onClick={() => setSheet("nueva")}>Publicar clase</Boton>}
      />

      {error && (
        <div className="mt-6">
          <Aviso
            tono="danger"
            titulo="No pudimos cargar las clases"
            acciones={
              <Boton variante="secundario" tamano="sm" onClick={reintentar}>
                Reintentar
              </Boton>
            }
          >
            {error}
          </Aviso>
        </div>
      )}

      <div className="mt-8">
        {clases === null ? (
          error ? null : (
            <Cargando etiqueta="Cargando clases">
              <div className="space-y-4">
                <EsqueletoClase />
                <EsqueletoClase />
                <EsqueletoClase />
              </div>
            </Cargando>
          )
        ) : clases.length === 0 ? (
          <Vacio icono="calendar" titulo="Todavía no hay clases de diagnóstico">
            Cuando publiques una, la vas a ver acá con sus lugares y su lista de espera.
          </Vacio>
        ) : (
          <>
            <TablaClases clases={ordenadas} ahora={ahora} onEditar={setSheet} onCancelar={pedirCancelar} />
            <ul className="space-y-4 md:hidden">
              {ordenadas.map((c) => (
                <TarjetaClase key={c.id} clase={c} ahora={ahora} onEditar={setSheet} onCancelar={pedirCancelar} />
              ))}
            </ul>
          </>
        )}
      </div>

      {sheet && (
        <ClaseForm
          key={sheet === "nueva" ? "nueva" : sheet.id}
          clase={sheet === "nueva" ? undefined : sheet}
          onCerrar={() => setSheet(null)}
          onGuardada={onGuardada}
        />
      )}

      <Dialogo
        abierto={aCancelar !== null}
        onCerrar={() => {
          if (!cancelando) setACancelar(null);
        }}
        titulo={aCancelar ? `Cancelar la clase "${aCancelar.titulo}"` : ""}
        pie={
          <>
            <Boton variante="secundario" onClick={() => setACancelar(null)} disabled={cancelando}>
              Volver
            </Boton>
            <Boton variante="peligro" onClick={confirmarCancelar} disabled={cancelando}>
              {cancelando ? "Cancelando…" : "Cancelar clase"}
            </Boton>
          </>
        }
      >
        <p>
          Se cancelan todas las inscripciones, también las de la lista de espera, y no se genera ninguna
          sanción. Esta acción no se puede deshacer.
        </p>
        {inscriptosDeLaClase + enEsperaDeLaClase > 0 && (
          <p className="mt-2">
            Ahora hay {inscriptosDeLaClase} {inscriptosDeLaClase === 1 ? "lugar ocupado" : "lugares ocupados"} y{" "}
            {enEsperaDeLaClase} en espera.
          </p>
        )}
        {errorCancelar && (
          <Aviso tono="danger" titulo="No se pudo cancelar" className="mt-3">
            {errorCancelar}
          </Aviso>
        )}
      </Dialogo>

      <Toast mensaje={toast} onCerrar={() => setToast(null)} conLateral />
    </Pagina>
  );
}

interface PropsFila {
  clase: DiagnosticoResponse;
  ahora: number | null;
  onEditar: (clase: DiagnosticoResponse) => void;
  onCancelar: (clase: DiagnosticoResponse) => void;
}

function EstadoClase({ clase, ahora }: { clase: DiagnosticoResponse; ahora: number | null }) {
  // Sin hora real no se calcula estado temporal ("En curso"): se muestra el estado persistido.
  const e = ahora === null ? ESTADOS_PERSISTIDOS[clase.estado] : ESTADOS[estadoVisualClase(clase, ahora)];
  return (
    <Chip tono={e.tono} icono={e.icono}>
      {e.etiqueta}
    </Chip>
  );
}

function Lugares({ clase }: { clase: DiagnosticoResponse }) {
  return (
    <>
      <p className="text-[15px] text-ink">
        {lugaresOcupados(clase)} de {clase.cupo} lugares ocupados
      </p>
      <p className="mt-0.5 text-[14px] text-ink-2">
        {clase.enEspera > 0 ? `${clase.enEspera} en espera` : "Sin lista de espera"}
      </p>
    </>
  );
}

function Acciones({ clase, ahora, onEditar, onCancelar }: PropsFila) {
  // Sin hora real no se exponen acciones que dependen del tiempo.
  const editable = ahora !== null && puedeEditarClase(clase, ahora);
  const cancelable = ahora !== null && clase.estado === "Publicada" && !yaEmpezo(clase, ahora);
  return (
    <div className="flex flex-wrap gap-2">
      <Link
        href={`/panel/facultad/${clase.id}`}
        className={clasesBoton({ variante: "secundario", tamano: "sm" })}
        aria-label={`Ver inscriptos de ${clase.titulo}`}
      >
        Ver inscriptos
      </Link>
      {editable && (
        <Boton variante="secundario" tamano="sm" onClick={() => onEditar(clase)} aria-label={`Editar ${clase.titulo}`}>
          Editar
        </Boton>
      )}
      {cancelable && (
        <Boton variante="peligro" tamano="sm" onClick={() => onCancelar(clase)} aria-label={`Cancelar ${clase.titulo}`}>
          Cancelar
        </Boton>
      )}
    </div>
  );
}

function TablaClases({ clases, ahora, onEditar, onCancelar }: { clases: DiagnosticoResponse[] } & Omit<PropsFila, "clase">) {
  return (
    <div className="hidden overflow-x-auto rounded-card bg-surface shadow-[0_0_0_1px_var(--color-line)] md:block dark:shadow-none">
      <table className="w-full text-left">
        <caption className="sr-only">Clases de diagnóstico</caption>
        <thead>
          <tr className="text-[14px] text-ink-2">
            <th scope="col" className="px-5 py-3 font-medium">Clase</th>
            <th scope="col" className="px-5 py-3 font-medium">Fecha y lugar</th>
            <th scope="col" className="px-5 py-3 font-medium">Lugares</th>
            <th scope="col" className="px-5 py-3 font-medium">Estado</th>
            <th scope="col" className="px-5 py-3 font-medium">
              <span className="sr-only">Acciones</span>
            </th>
          </tr>
        </thead>
        <tbody>
          {clases.map((c) => (
            <tr key={c.id} className="border-t border-line align-top">
              <th scope="row" className="px-5 py-4 text-left text-[15px] font-medium text-ink">
                <span className="block">{c.titulo}</span>
                <span className="mt-0.5 block text-[14px] font-normal text-ink-2">{c.carreraNombre}</span>
              </th>
              <td className="px-5 py-4 text-[15px] text-ink">
                {formatFechaHoraAR(c.fechaHoraInicio)}
                <span className="mt-0.5 block text-[14px] text-ink-2">{c.lugar}</span>
              </td>
              <td className="px-5 py-4">
                <Lugares clase={c} />
              </td>
              <td className="px-5 py-4">
                <EstadoClase clase={c} ahora={ahora} />
              </td>
              <td className="px-5 py-4">
                <Acciones clase={c} ahora={ahora} onEditar={onEditar} onCancelar={onCancelar} />
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function TarjetaClase({ clase, ahora, onEditar, onCancelar }: PropsFila) {
  return (
    <li className="grid gap-3 rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-base font-semibold text-ink">{clase.titulo}</h2>
        <EstadoClase clase={clase} ahora={ahora} />
      </div>
      <p className="-mt-2 text-[14px] text-ink-2">{clase.carreraNombre}</p>
      <div>
        <p className="text-[15px] text-ink">{formatFechaHoraAR(clase.fechaHoraInicio)}</p>
        <p className="mt-0.5 text-[14px] text-ink-2">{clase.lugar}</p>
      </div>
      <div>
        <Lugares clase={clase} />
      </div>
      <Acciones clase={clase} ahora={ahora} onEditar={onEditar} onCancelar={onCancelar} />
    </li>
  );
}

function EsqueletoClase() {
  return (
    <div aria-hidden="true" className="rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
      <div className="space-y-2">
        <Esqueleto className="h-5 w-48" />
        <Esqueleto className="h-4 w-36" />
        <Esqueleto className="h-4 w-56" />
        <Esqueleto className="h-4 w-40" />
      </div>
    </div>
  );
}