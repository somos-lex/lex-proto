"use client";

// Sección "Por avisar": como el producto no manda emails, esto es el insumo
// para que el admin avise a mano a quien todavía no respondió una propuesta o
// una reconfirmación, dentro de la ventana elegida.

import { useEffect, useState } from "react";
import {
  listarPorAvisar,
  emailsFaltantesPropuesta,
  emailsFaltantesReconfirmacion,
  pendientesDePropuesta,
  pendientesDeReconfirmacion,
  VENTANAS_POR_AVISAR,
  type ColasPorAvisar,
  type PropuestaPorVencer,
  type ReconfirmacionProxima,
} from "@/lib/colasAdmin";
import { formatFechaHoraCortaAR } from "@/lib/fechas";
import { formatearCuentaRegresiva } from "@/lib/colas";
import { useAhora } from "@/lib/useAhora";
import { ApiError } from "@/lib/api";
import { Aviso } from "@/components/ds/Aviso";
import { Boton } from "@/components/Boton";
import { Chip } from "@/components/ds/Chip";
import { Cargando, Esqueleto, Vacio } from "@/components/ds/Estados";
import { Toast } from "@/components/ds/Toast";
import { TituloSeccion } from "@/components/trabajo/Pagina";
import { Segmentado } from "./Segmentado";

async function copiarAlPortapapeles(texto: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(texto);
    return true;
  } catch {
    return false;
  }
}

export function PorAvisar() {
  const [horas, setHoras] = useState<number>(24);
  const [datos, setDatos] = useState<ColasPorAvisar | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);
  const [toast, setToast] = useState<string | null>(null);
  const ahora = useAhora();

  useEffect(() => {
    let cancelado = false;
    listarPorAvisar(horas)
      .then((data) => {
        if (!cancelado) {
          setDatos(data);
          setError(null);
        }
      })
      .catch((err) => {
        if (!cancelado) {
          setError(err instanceof ApiError ? err.message : "No pudimos cargar a quién avisar.");
        }
      })
      .finally(() => {
        if (!cancelado) setLoading(false);
      });
    return () => {
      cancelado = true;
    };
  }, [horas, version]);

  function cambiarHoras(h: number) {
    setLoading(true);
    setHoras(h);
  }

  function reintentar() {
    setLoading(true);
    setVersion((v) => v + 1);
  }

  async function copiar(emails: string[], etiqueta: string) {
    if (emails.length === 0) return;
    const ok = await copiarAlPortapapeles(emails.join(", "));
    setToast(
      ok
        ? `Copiaste ${emails.length === 1 ? "el email" : `los ${emails.length} emails`} de ${etiqueta}.`
        : "No pudimos copiar al portapapeles. Copiá el texto a mano.",
    );
  }

  const emailsPropuestas = (datos?.propuestasPorVencer ?? []).flatMap(emailsFaltantesPropuesta);
  const emailsReconfirmaciones = (datos?.reconfirmacionesProximas ?? []).flatMap(emailsFaltantesReconfirmacion);

  return (
    <div className="grid gap-6">
      <Segmentado
        etiqueta="Ventana de aviso"
        valor={horas}
        onCambiar={cambiarHoras}
        opciones={VENTANAS_POR_AVISAR.map((h) => ({ valor: h, etiqueta: `${h} h` }))}
      />

      {error && (
        <Aviso
          tono="danger"
          titulo="No pudimos cargar a quién avisar"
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
        <Cargando etiqueta="Cargando a quién avisar">
          <div className="space-y-3">
            <Esqueleto className="h-24 w-full rounded-card" />
            <Esqueleto className="h-24 w-full rounded-card" />
          </div>
        </Cargando>
      ) : !error && datos ? (
        <>
          <section>
            <TituloSeccion
              fin={
                emailsPropuestas.length > 0 && (
                  <Boton
                    variante="tonal"
                    tamano="sm"
                    onClick={() => copiar(emailsPropuestas, "las propuestas por vencer")}
                  >
                    Copiar emails
                  </Boton>
                )
              }
            >
              Propuestas por vencer
            </TituloSeccion>
            {datos.propuestasPorVencer.length === 0 ? (
              <Vacio icono="clock" titulo="Nadie tiene una propuesta por vencer" className="text-[15px]">
                Dentro de las próximas {horas} horas no hay propuestas esperando aceptación.
              </Vacio>
            ) : (
              <ul className="grid gap-3">
                {datos.propuestasPorVencer.map((p) => (
                  <FilaPropuesta key={p.emparejamientoId} p={p} ahora={ahora} onCopiar={copiar} />
                ))}
              </ul>
            )}
          </section>

          <section>
            <TituloSeccion
              fin={
                emailsReconfirmaciones.length > 0 && (
                  <Boton
                    variante="tonal"
                    tamano="sm"
                    onClick={() => copiar(emailsReconfirmaciones, "las reconfirmaciones próximas")}
                  >
                    Copiar emails
                  </Boton>
                )
              }
            >
              Reconfirmaciones próximas
            </TituloSeccion>
            {datos.reconfirmacionesProximas.length === 0 ? (
              <Vacio icono="clock" titulo="Nadie tiene una reconfirmación próxima" className="text-[15px]">
                Dentro de las próximas {horas} horas no hay turnos confirmados esperando reconfirmación.
              </Vacio>
            ) : (
              <ul className="grid gap-3">
                {datos.reconfirmacionesProximas.map((r) => (
                  <FilaReconfirmacion key={r.emparejamientoId} r={r} ahora={ahora} onCopiar={copiar} />
                ))}
              </ul>
            )}
          </section>
        </>
      ) : null}

      <Toast mensaje={toast} onCerrar={() => setToast(null)} conLateral />
    </div>
  );
}

function FilaPropuesta({
  p,
  ahora,
  onCopiar,
}: {
  p: PropuestaPorVencer;
  ahora: number | null;
  onCopiar: (emails: string[], etiqueta: string) => void;
}) {
  const pendientes = pendientesDePropuesta(p);
  const emails = emailsFaltantesPropuesta(p);
  const cuenta = ahora != null ? formatearCuentaRegresiva(p.venceAceptacionEn, ahora) : null;
  return (
    <li className="rounded-card bg-surface p-4 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <p className="font-semibold text-ink">{p.canalNombre}</p>
          <p className="text-[14px] text-ink-2">{p.materiaNombre}</p>
          <p className="mt-1 text-[14px] text-ink-2">
            {formatFechaHoraCortaAR(p.fechaHoraPropuesta)} · {p.lugar}
          </p>
        </div>
        {cuenta && (
          <Chip tono={cuenta.urgente ? "danger" : "warn"} icono="clock">
            Para aceptar: {cuenta.texto}
          </Chip>
        )}
      </div>
      <div className="mt-3 border-t border-line pt-3">
        <p className="text-[14px] font-semibold text-ink-2">Falta responder</p>
        <ul className="mt-1 grid gap-0.5 text-[14px] text-ink-2">
          {pendientes.map((texto) => (
            <li key={texto}>{texto}</li>
          ))}
        </ul>
        {emails.length > 0 && (
          <Boton
            variante="secundario"
            tamano="sm"
            className="mt-2.5"
            onClick={() => onCopiar(emails, `${p.canalNombre} (${formatFechaHoraCortaAR(p.fechaHoraPropuesta)})`)}
          >
            Copiar emails
          </Boton>
        )}
      </div>
    </li>
  );
}

function FilaReconfirmacion({
  r,
  ahora,
  onCopiar,
}: {
  r: ReconfirmacionProxima;
  ahora: number | null;
  onCopiar: (emails: string[], etiqueta: string) => void;
}) {
  const pendientes = pendientesDeReconfirmacion(r);
  const emails = emailsFaltantesReconfirmacion(r);
  const cuenta = ahora != null ? formatearCuentaRegresiva(r.reconfirmarHasta, ahora) : null;
  return (
    <li className="rounded-card bg-surface p-4 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <p className="font-semibold text-ink">{r.canalNombre}</p>
          <p className="text-[14px] text-ink-2">{r.materiaNombre}</p>
          <p className="mt-1 text-[14px] text-ink-2">
            {formatFechaHoraCortaAR(r.fechaHoraPropuesta)} · {r.lugar}
          </p>
        </div>
        {cuenta && (
          <Chip tono={cuenta.urgente ? "danger" : "warn"} icono="clock">
            Para reconfirmar: {cuenta.texto}
          </Chip>
        )}
      </div>
      <div className="mt-3 border-t border-line pt-3">
        <p className="text-[14px] font-semibold text-ink-2">Falta responder</p>
        <ul className="mt-1 grid gap-0.5 text-[14px] text-ink-2">
          {pendientes.map((texto) => (
            <li key={texto}>{texto}</li>
          ))}
        </ul>
        {emails.length > 0 && (
          <Boton
            variante="secundario"
            tamano="sm"
            className="mt-2.5"
            onClick={() => onCopiar(emails, `${r.canalNombre} (${formatFechaHoraCortaAR(r.fechaHoraPropuesta)})`)}
          >
            Copiar emails
          </Boton>
        )}
      </div>
    </li>
  );
}
