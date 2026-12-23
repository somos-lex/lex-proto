"use client";

import { useState } from "react";
import Link from "next/link";
import {
  cancelarInscripcionDiagnostico,
  confirmarInscripcionDiagnostico,
  etiquetaEstadoInscripcion,
  puedeCancelarInscripcion,
  puedeConfirmarInscripcion,
  textoCuentaRegresivaConfirmacion,
  type InscripcionDiagnosticoResponse,
} from "@/lib/diagnosticos";
import { formatFechaHoraAR } from "@/lib/practicas";
import { ApiError } from "@/lib/api";
import { Boton } from "@/components/Boton";
import { Aviso } from "@/components/ds/Aviso";
import { Chip, type TonoChip } from "@/components/ds/Chip";
import { Dialogo } from "@/components/ds/Dialogo";
import type { NombreIcono } from "@/components/Icono";

const META_ESTADO: Record<
  InscripcionDiagnosticoResponse["estado"],
  { tono: TonoChip; icono: NombreIcono }
> = {
  Inscripta: { tono: "info", icono: "calendar" },
  EnEspera: { tono: "warn", icono: "clock" },
  Confirmada: { tono: "ok", icono: "check" },
  Asistio: { tono: "ok", icono: "check-circle" },
  Ausente: { tono: "danger", icono: "alert" },
  Cancelada: { tono: "neutro", icono: "x" },
};

function motivoCancelacionTexto(motivo: InscripcionDiagnosticoResponse["motivoCancelacion"]): string | null {
  switch (motivo) {
    case "PorElPaciente":
      return "Cancelaste esta inscripción.";
    case "NoConfirmo":
      return "La inscripción se canceló porque no se confirmó a tiempo.";
    case "ClaseCancelada":
      return "La clase fue cancelada por la facultad.";
    default:
      return null;
  }
}

export function InscripcionDiagnosticoCard({
  inscripcion: i,
  ahoraMs,
  onConfirmada,
  onCancelada,
}: {
  inscripcion: InscripcionDiagnosticoResponse;
  ahoraMs: number | null;
  onConfirmada: (actualizada: InscripcionDiagnosticoResponse) => void;
  onCancelada: (id: number) => void;
}) {
  const [confirmando, setConfirmando] = useState(false);
  const [errorConfirmar, setErrorConfirmar] = useState<string | null>(null);
  const [dialogoCancelar, setDialogoCancelar] = useState(false);
  const [cancelando, setCancelando] = useState(false);
  const [errorCancelar, setErrorCancelar] = useState<string | null>(null);

  const meta = META_ESTADO[i.estado];
  const ahora = ahoraMs ?? 0;
  const puedeConfirmar = ahoraMs !== null && puedeConfirmarInscripcion(i, ahora);
  const puedeCancelar = ahoraMs !== null && puedeCancelarInscripcion(i, ahora);
  const cuentaRegresiva =
    ahoraMs !== null ? textoCuentaRegresivaConfirmacion(i, ahora) : null;
  const antesDeVentana =
    i.estado === "Inscripta" && ahoraMs !== null && ahoraMs < new Date(i.puedeConfirmarDesde).getTime();
  const motivo = motivoCancelacionTexto(i.motivoCancelacion);

  async function handleConfirmar() {
    setConfirmando(true);
    setErrorConfirmar(null);
    try {
      const actualizada = await confirmarInscripcionDiagnostico(i.id);
      onConfirmada(actualizada);
    } catch (err) {
      setErrorConfirmar(
        err instanceof ApiError ? err.message : "No pudimos confirmar la asistencia. Probá de nuevo.",
      );
    } finally {
      setConfirmando(false);
    }
  }

  async function handleCancelar() {
    setCancelando(true);
    setErrorCancelar(null);
    try {
      await cancelarInscripcionDiagnostico(i.id);
      setDialogoCancelar(false);
      onCancelada(i.id);
    } catch (err) {
      setErrorCancelar(
        err instanceof ApiError ? err.message : "No pudimos cancelar la inscripción. Probá de nuevo.",
      );
    } finally {
      setCancelando(false);
    }
  }

  return (
    <li className="flex flex-col justify-between gap-4 rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
      <div>
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="flex flex-wrap items-center gap-2">
            <Chip tono={meta.tono} icono={meta.icono}>
              {etiquetaEstadoInscripcion(i)}
            </Chip>
            <Chip tono="neutro" icono="user">
              {i.pacienteNombre}
            </Chip>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {puedeConfirmar && (
              <Boton variante="primario" tamano="sm" onClick={handleConfirmar} disabled={confirmando}>
                {confirmando ? "Confirmando…" : "Confirmar asistencia"}
              </Boton>
            )}
            {puedeCancelar && (
              <Boton
                variante="secundario"
                tamano="sm"
                onClick={() => {
                  setErrorCancelar(null);
                  setDialogoCancelar(true);
                }}
              >
                Cancelar inscripción
              </Boton>
            )}
          </div>
        </div>

        <h3 className="mt-3 text-base font-medium text-ink sm:text-[17px]">
          <Link href={`/diagnosticos/${i.claseId}`} className="hover:underline">
            {i.claseTitulo}
          </Link>
        </h3>

        <p className="mt-1 flex flex-wrap items-center gap-x-2 text-[15px] text-ink-2">
          <span className="font-medium text-ink first-letter:uppercase">
            {formatFechaHoraAR(i.fechaHoraInicio)}
          </span>
          <span className="text-ink-3">·</span>
          <span>{i.lugar}</span>
        </p>

        {antesDeVentana && (
          <p className="mt-3 text-[14px] text-ink-3">
            Vas a poder confirmar la asistencia más cerca de la fecha de la clase.
          </p>
        )}

        {cuentaRegresiva && (
          <p className="mt-3 text-[14px] font-medium text-ink-2">{cuentaRegresiva}</p>
        )}

        {i.estado === "EnEspera" && (
          <p className="mt-3 text-[14px] text-ink-2">
            Si se libera un lugar, tu inscripción se actualiza automáticamente.
          </p>
        )}

        {motivo && <p className="mt-3 text-[14px] text-ink-3">{motivo}</p>}

        {errorConfirmar && (
          <div className="mt-3">
            <Aviso tono="danger" titulo="No pudimos confirmar">
              {errorConfirmar}
            </Aviso>
          </div>
        )}
      </div>

      <Dialogo
        abierto={dialogoCancelar}
        onCerrar={() => !cancelando && setDialogoCancelar(false)}
        titulo="Cancelar inscripción"
        pie={
          <>
            <Boton variante="secundario" onClick={() => setDialogoCancelar(false)} disabled={cancelando}>
              Volver
            </Boton>
            <Boton variante="peligro" onClick={handleCancelar} disabled={cancelando}>
              {cancelando ? "Cancelando…" : "Sí, cancelar inscripción"}
            </Boton>
          </>
        }
      >
        <p>
          ¿Querés cancelar la inscripción de{" "}
          <strong className="text-ink font-medium">{i.pacienteNombre}</strong> a{" "}
          <strong className="text-ink font-medium">{i.claseTitulo}</strong>?
        </p>
        {errorCancelar && (
          <Aviso tono="danger" titulo="No pudimos cancelar">
            {errorCancelar}
          </Aviso>
        )}
      </Dialogo>
    </li>
  );
}