"use client";

// Tarjeta de un emparejamiento del Banco de Turnos (propuesta, confirmación,
// espera a la otra parte o caída). Se usa tanto primero en el Inicio del panel
// (/panel) como en "Mis esperas" (/panel/espera).
//
// Regla de color (sistema de diseño F3-5):
//   - te toca actuar -> acento (accent-soft / botón primario)
//   - esperando a la otra parte -> neutro
//   - turno firme / realizado -> ok
//   - caída -> Aviso info (volviste conservando tu lugar) o warn (perdiste el lugar)

import { useState } from "react";
import Link from "next/link";
import {
  aceptarEmparejamiento,
  explicacionCaida,
  formatearCuentaRegresiva,
  rechazarEmparejamiento,
  reconfirmarEmparejamiento,
  teTocaEmparejamiento,
  type EmparejamientoResponse,
} from "@/lib/colas";
import { formatFechaHoraCortaAR } from "@/lib/fechas";
import { formatFechaHoraAR } from "@/lib/practicas";
import { useAhora } from "@/lib/useAhora";
import { Boton, clasesBoton } from "@/components/Boton";
import { Icono } from "@/components/Icono";
import { Aviso } from "@/components/ds/Aviso";
import { Chip, type TonoChip } from "@/components/ds/Chip";
import { Dialogo } from "@/components/ds/Dialogo";
import { mensajeDeError } from "@/components/panel/useCarga";

function capitalizar(texto: string): string {
  return texto.charAt(0).toUpperCase() + texto.slice(1);
}

export function ordenarEmparejamientos(lista: EmparejamientoResponse[]): EmparejamientoResponse[] {
  const prioridad = (e: EmparejamientoResponse) => {
    if (e.estado === "PendienteAceptacion" && !e.acepte) return 0;
    if (e.estado === "Confirmado" && !e.reconfirme) return 1;
    if (e.estado === "PendienteAceptacion") return 2;
    if (e.estado === "Confirmado" && !e.reconfirmoElOtro) return 3;
    if (e.estado === "Confirmado") return 4;
    if (e.estado === "Caido") return 5;
    return 6;
  };
  const plazoDe = (e: EmparejamientoResponse) => {
    if (e.estado === "PendienteAceptacion") return e.venceAceptacionEn;
    if (e.estado === "Confirmado" && e.reconfirmarHasta) return e.reconfirmarHasta;
    return e.fechaHoraPropuesta;
  };
  return [...lista].sort((a, b) => {
    const diff = prioridad(a) - prioridad(b);
    if (diff !== 0) return diff;
    return plazoDe(a).localeCompare(plazoDe(b));
  });
}

export function PropuestaCard({
  emparejamiento: e,
  onActualizado,
  tituloComo = "h3",
}: {
  emparejamiento: EmparejamientoResponse;
  onActualizado: (mensaje: string, actualizado: EmparejamientoResponse) => void;
  tituloComo?: "h2" | "h3" | "h4";
}) {
  const ahora = useAhora();
  const [enviando, setEnviando] = useState<"aceptar" | "rechazar" | "reconfirmar" | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [confirmarRechazo, setConfirmarRechazo] = useState(false);

  const Titulo = tituloComo;
  const teToca = teTocaEmparejamiento(e);
  const caida = e.estado === "Caido" ? explicacionCaida(e) : null;

  let chip: { tono: TonoChip; icono: "clock" | "check-circle" | "refresh" | "alert"; texto: string };
  if (e.estado === "PendienteAceptacion") {
    chip = !e.acepte
      ? { tono: "acento", icono: "clock", texto: "Propuesta pendiente · te toca responder" }
      : { tono: "neutro", icono: "clock", texto: "Esperando a la otra parte" };
  } else if (e.estado === "Confirmado") {
    if (!e.reconfirme) {
      chip = { tono: "acento", icono: "check-circle", texto: "Confirmado · te toca reconfirmar" };
    } else if (!e.reconfirmoElOtro) {
      chip = { tono: "neutro", icono: "clock", texto: "Reconfirmaste · esperando a la otra parte" };
    } else {
      chip = { tono: "ok", icono: "check-circle", texto: "Turno firme" };
    }
  } else if (e.estado === "Caido" && caida) {
    chip = caida.conservasteLugar
      ? { tono: "info", icono: "refresh", texto: "Caída · volviste a la cola" }
      : { tono: "warn", icono: "alert", texto: "Caída · perdiste el lugar" };
  } else {
    chip = { tono: "ok", icono: "check-circle", texto: "Realizado" };
  }

  // Plazo con cuenta regresiva
  let limiteIso: string | null = null;
  let etiquetaLimite = "";
  if (e.estado === "PendienteAceptacion") {
    limiteIso = e.venceAceptacionEn;
    etiquetaLimite = !e.acepte ? "Para aceptar" : "Plazo de la otra parte";
  } else if (e.estado === "Confirmado" && e.reconfirmarHasta && (!e.reconfirme || !e.reconfirmoElOtro)) {
    limiteIso = e.reconfirmarHasta;
    etiquetaLimite = !e.reconfirme ? "Para reconfirmar" : "Reconfirmación de la otra parte";
  }

  const cuenta = limiteIso && ahora !== null ? formatearCuentaRegresiva(limiteIso, ahora) : null;

  // Texto claro sobre el estado de la otra parte
  let estadoPartes: string | null = null;
  if (e.estado === "PendienteAceptacion") {
    if (!e.acepte) {
      estadoPartes = e.aceptoElOtro
        ? "La otra parte ya aceptó. Falta tu respuesta para confirmar el turno."
        : "Todavía no respondió ninguna de las dos partes. Si aceptan las dos, el turno se confirma.";
    } else {
      estadoPartes =
        "Ya aceptaste esta propuesta. Si la otra persona no acepta o rechaza, volvés a la cola conservando tu lugar.";
    }
  } else if (e.estado === "Confirmado") {
    if (!e.reconfirme) {
      estadoPartes = e.reconfirmoElOtro
        ? "La otra parte ya reconfirmó. Reconfirmá tu asistencia para dejar el turno firme."
        : "Las dos partes aceptaron el turno. Falta reconfirmar asistencia antes del plazo límite.";
    } else if (!e.reconfirmoElOtro) {
      estadoPartes =
        "Ya reconfirmaste tu asistencia. Si la otra persona no reconfirma a tiempo, el turno se cancela y volvés a la cola conservando tu lugar.";
    } else {
      estadoPartes = "Las dos partes reconfirmaron. El turno está firme.";
    }
  }

  async function handleAceptar() {
    setEnviando("aceptar");
    setError(null);
    try {
      const res = await aceptarEmparejamiento(e.id);
      const msg =
        res.estado === "Confirmado"
          ? `Confirmaste el turno de ${e.canalNombre}. Acordate de reconfirmar antes del plazo.`
          : `Aceptaste la propuesta de ${e.canalNombre}. Esperamos la respuesta de la otra parte.`;
      onActualizado(msg, res);
    } catch (err) {
      setError(mensajeDeError(err));
    } finally {
      setEnviando(null);
    }
  }

  async function handleRechazar() {
    setEnviando("rechazar");
    setError(null);
    try {
      const res = await rechazarEmparejamiento(e.id);
      setConfirmarRechazo(false);
      onActualizado(
        `Rechazaste la propuesta de ${e.canalNombre}. Saliste de la cola sin plantón.`,
        res,
      );
    } catch (err) {
      setError(mensajeDeError(err));
      setConfirmarRechazo(false);
    } finally {
      setEnviando(null);
    }
  }

  async function handleReconfirmar() {
    setEnviando("reconfirmar");
    setError(null);
    try {
      const res = await reconfirmarEmparejamiento(e.id);
      const msg = res.reconfirmoElOtro
        ? `Reconfirmaste tu asistencia en ${e.canalNombre}. El turno ya está firme.`
        : `Reconfirmaste tu asistencia en ${e.canalNombre}. Esperamos la reconfirmación de la otra parte.`;
      onActualizado(msg, res);
    } catch (err) {
      setError(mensajeDeError(err));
    } finally {
      setEnviando(null);
    }
  }

  const ocupada = enviando !== null;
  const contraparte =
    e.lado === "Estudiante"
      ? `Paciente: ${e.pacienteNombre}`
      : `Estudiante: ${e.estudianteNombre}`;

  return (
    <>
      <article
        aria-labelledby={`emp-${e.id}`}
        className="grid gap-4 rounded-card bg-surface p-4 shadow-[0_0_0_1px_var(--color-line)] md:p-5 dark:shadow-none"
      >
        <div className="flex flex-wrap items-center gap-2">
          <Chip tono={chip.tono} icono={chip.icono}>
            {chip.texto}
          </Chip>
          <Chip
            tono="neutro"
            icono={e.lado === "Estudiante" ? "cap" : "user"}
          >
            {e.lado === "Estudiante" ? "Como estudiante" : `Para ${e.pacienteNombre}`}
          </Chip>
        </div>

        <div className="grid gap-1">
          <Titulo id={`emp-${e.id}`} className="text-title-3 text-ink [overflow-wrap:anywhere]">
            <Link href={`/canales/${e.canalId}`} className="text-ink no-underline hover:underline">
              {e.canalNombre}
            </Link>
          </Titulo>
          <p className="text-[15px] text-ink-2">{contraparte}</p>
        </div>

        <div className="grid gap-1.5 text-[15px] leading-[1.45] text-ink">
          <p className="flex items-start gap-2">
            <Icono nombre="calendar" className="mt-0.5 size-[18px] text-ink-2" />
            <span>
              <strong className="font-semibold">{capitalizar(formatFechaHoraAR(e.fechaHoraPropuesta))}</strong>{" "}
              <span className="text-ink-2">(hora de Argentina)</span>
            </span>
          </p>
          <p className="flex items-start gap-2">
            <Icono nombre="pin" className="mt-0.5 size-[18px] text-ink-2" />
            <span className="min-w-0 [overflow-wrap:anywhere]">{e.lugar}</span>
          </p>
        </div>

        {limiteIso && (
          <div
            className={`flex flex-wrap items-center justify-between gap-x-4 gap-y-1 rounded-notice px-3.5 py-2.5 text-[14px] leading-[1.4] ${
              teToca ? "bg-accent-soft text-on-accent-soft" : "bg-surface-2 text-ink-2"
            }`}
          >
            <div className="flex items-center gap-2">
              <Icono nombre="clock" className="size-4 shrink-0" />
              <span className="font-semibold">{etiquetaLimite}:</span>
              <span className="min-h-[20px] font-bold tabular-nums">
                {cuenta ? cuenta.texto : "Plazo vigente"}
              </span>
            </div>
            <span className="tabular-nums opacity-90">
              Hasta el {formatFechaHoraCortaAR(limiteIso)} (hora AR)
            </span>
          </div>
        )}

        {estadoPartes && (
          <p className="text-[15px] leading-[1.45] text-ink-2">{estadoPartes}</p>
        )}

        {caida && (
          <Aviso
            tono={caida.conservasteLugar ? "info" : "warn"}
            titulo={caida.titulo}
            acciones={
              !caida.conservasteLugar ? (
                <Link
                  href={`/canales/${e.canalId}`}
                  className={clasesBoton({ variante: "secundario", tamano: "sm" })}
                >
                  Volver a anotarme en este canal
                </Link>
              ) : undefined
            }
          >
            {caida.detalle}
          </Aviso>
        )}

        {error && (
          <Aviso tono="danger" titulo="No pudimos completar la acción.">
            {error}
          </Aviso>
        )}

        {((e.estado === "PendienteAceptacion") ||
          (e.estado === "Confirmado" && (!e.reconfirme || e.practicaClinicaId !== null))) && (
          <div className="flex flex-wrap items-center gap-2 pt-0.5">
            {e.estado === "PendienteAceptacion" && !e.acepte && (
              <Boton tamano="sm" disabled={ocupada} aria-busy={enviando === "aceptar" || undefined} onClick={handleAceptar}>
                {enviando === "aceptar" ? "Aceptando…" : "Aceptar propuesta"}
              </Boton>
            )}
            {e.estado === "PendienteAceptacion" && (
              <Boton
                variante={!e.acepte ? "secundario" : "texto"}
                tamano="sm"
                disabled={ocupada}
                onClick={() => setConfirmarRechazo(true)}
              >
                {!e.acepte ? "Rechazar" : "Rechazar propuesta"}
              </Boton>
            )}
            {e.estado === "Confirmado" && !e.reconfirme && (
              <Boton
                tamano="sm"
                disabled={ocupada}
                aria-busy={enviando === "reconfirmar" || undefined}
                onClick={handleReconfirmar}
              >
                {enviando === "reconfirmar" ? "Reconfirmando…" : "Reconfirmar asistencia"}
              </Boton>
            )}
            {e.estado === "Confirmado" && e.practicaClinicaId !== null && (
              <Link
                href={e.lado === "Estudiante" ? "/panel/practicas" : "/panel/inscripciones"}
                className={clasesBoton({ variante: "secundario", tamano: "sm" })}
              >
                {e.lado === "Estudiante" ? "Ver en Turnos que publico" : "Ver en Mis turnos del Banco"}
              </Link>
            )}
          </div>
        )}
      </article>

      {confirmarRechazo && (
        <Dialogo
          abierto={true}
          onCerrar={() => setConfirmarRechazo(false)}
          titulo={`¿Rechazar la propuesta de ${e.canalNombre}?`}
          pie={
            <>
              <Boton
                variante="secundario"
                onClick={() => setConfirmarRechazo(false)}
                disabled={ocupada}
              >
                Volver
              </Boton>
              <Boton
                variante="peligro"
                onClick={handleRechazar}
                disabled={ocupada}
                aria-busy={enviando === "rechazar" || undefined}
              >
                {enviando === "rechazar" ? "Rechazando…" : "Sí, rechazar propuesta"}
              </Boton>
            </>
          }
        >
          <p>
            No suma plantón, pero salís de la cola. Si querés volver a esperar en este canal, vas a tener que anotarte de
            nuevo.
          </p>
          <p>La otra persona vuelve a la cola conservando su lugar original.</p>
        </Dialogo>
      )}
    </>
  );
}
