"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import {
  listarMisInscripcionesDiagnostico,
  type InscripcionDiagnosticoResponse,
} from "@/lib/diagnosticos";
import { ApiError } from "@/lib/api";
import { useAhora } from "@/lib/useAhora";
import { RequireRole } from "@/components/RequireRole";
import { Boton, clasesBoton } from "@/components/Boton";
import { Aviso } from "@/components/ds/Aviso";
import { Cargando, Esqueleto, Vacio } from "@/components/ds/Estados";
import { Toast } from "@/components/ds/Toast";
import { EncabezadoPagina, Pagina, TituloSeccion } from "@/components/trabajo/Pagina";
import { InscripcionDiagnosticoCard } from "./InscripcionDiagnosticoCard";

export default function MisDiagnosticosPage() {
  return (
    <RequireRole roles={["Cliente"]} vista="Cliente">
      <MisDiagnosticos />
    </RequireRole>
  );
}

function MisDiagnosticos() {
  const [inscripciones, setInscripciones] = useState<InscripcionDiagnosticoResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);
  const [toast, setToast] = useState<string | null>(null);
  const ahora = useAhora();

  useEffect(() => {
    let cancelado = false;
    listarMisInscripcionesDiagnostico()
      .then((data) => {
        if (!cancelado) {
          setInscripciones(data);
          setError(null);
        }
      })
      .catch((err) => {
        if (!cancelado)
          setError(err instanceof ApiError ? err.message : "No pudimos cargar tus diagnósticos.");
      })
      .finally(() => {
        if (!cancelado) setLoading(false);
      });
    return () => {
      cancelado = true;
    };
  }, [version]);

  function recargar() {
    setLoading(true);
    setError(null);
    setVersion((v) => v + 1);
  }

  function handleConfirmada(actualizada: InscripcionDiagnosticoResponse) {
    setInscripciones((prev) => prev.map((i) => (i.id === actualizada.id ? actualizada : i)));
    setToast("Confirmaste tu asistencia.");
  }

  function handleCancelada(id: number) {
    setInscripciones((prev) =>
      prev.map((i) =>
        i.id === id
          ? { ...i, estado: "Cancelada", motivoCancelacion: "PorElPaciente", posicionEnEspera: null }
          : i,
      ),
    );
    setToast("La inscripción fue cancelada.");
    // Refrescar para reflejar promociones de lista de espera.
    setVersion((v) => v + 1);
  }

  const esProxima = (i: InscripcionDiagnosticoResponse) =>
    ahora !== null && ahora < new Date(i.fechaHoraInicio).getTime();
  const proximas = inscripciones.filter(esProxima);
  const anteriores = inscripciones.filter((i) => !esProxima(i));

  return (
    <Pagina>
      <EncabezadoPagina
        titulo="Mis diagnósticos"
        bajada="Tus inscripciones a clases de diagnóstico en la facultad."
        acciones={
          inscripciones.length > 0 && !loading ? (
            <Link href="/diagnosticos" className={clasesBoton({ variante: "secundario" })}>
              Ver clases disponibles
            </Link>
          ) : null
        }
      />

      {error && (
        <div className="mt-6">
          <Aviso
            tono="danger"
            titulo="No pudimos cargar tus diagnósticos"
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

      <div className="mt-8">
        {loading ? (
          <Cargando etiqueta="Cargando tus diagnósticos">
            <div className="space-y-4">
              <EsqueletoDiag />
              <EsqueletoDiag />
            </div>
          </Cargando>
        ) : inscripciones.length === 0 ? (
          <Vacio
            icono="steth"
            titulo="Todavía no tenés diagnósticos"
            acciones={
              <Link href="/diagnosticos" className={clasesBoton({ variante: "primario" })}>
                Ver clases de diagnóstico
              </Link>
            }
          >
            Cuando te anotes a una clase de diagnóstico, la vas a ver acá.
          </Vacio>
        ) : (
          <div className="space-y-10">
            {proximas.length > 0 && (
              <section>
                <TituloSeccion
                  fin={<span className="text-[15px] font-normal text-ink-3">({proximas.length})</span>}
                >
                  Próximos
                </TituloSeccion>
                <ul className="space-y-4">
                  {proximas.map((i) => (
                    <InscripcionDiagnosticoCard
                      key={i.id}
                      inscripcion={i}
                      ahoraMs={ahora}
                      onConfirmada={handleConfirmada}
                      onCancelada={handleCancelada}
                    />
                  ))}
                </ul>
              </section>
            )}

            {anteriores.length > 0 && (
              <section>
                <TituloSeccion
                  fin={<span className="text-[15px] font-normal text-ink-3">({anteriores.length})</span>}
                >
                  {proximas.length > 0 ? "Anteriores" : "Historial"}
                </TituloSeccion>
                <ul className="space-y-4">
                  {anteriores.map((i) => (
                    <InscripcionDiagnosticoCard
                      key={i.id}
                      inscripcion={i}
                      ahoraMs={ahora}
                      onConfirmada={handleConfirmada}
                      onCancelada={handleCancelada}
                    />
                  ))}
                </ul>
              </section>
            )}
          </div>
        )}
      </div>

      <Toast mensaje={toast} onCerrar={() => setToast(null)} conLateral />
    </Pagina>
  );
}

function EsqueletoDiag() {
  return (
    <div
      aria-hidden="true"
      className="rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none"
    >
      <div className="flex items-center justify-between gap-4">
        <div className="flex gap-2">
          <Esqueleto className="h-7 w-24 rounded-pill" />
          <Esqueleto className="h-7 w-28 rounded-pill" />
        </div>
        <Esqueleto className="h-10 w-28 rounded-control" />
      </div>
      <div className="mt-4 space-y-2">
        <Esqueleto className="h-5 w-2/5" />
        <Esqueleto className="h-4 w-3/5" />
        <Esqueleto className="h-3.5 w-1/3" />
      </div>
    </div>
  );
}