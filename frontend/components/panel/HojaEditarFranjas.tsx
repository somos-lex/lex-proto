"use client";

// Hoja para editar las franjas semanales de una entrada en cola (solo en Esperando).
// Conserva la fechaIngreso original: editar horarios no hace perder el lugar.

import { useEffect, useRef, useState, type FormEvent } from "react";
import { DIAS_SEMANA } from "@/lib/disponibilidad";
import {
  aHoraBackend,
  actualizarFranjasEntrada,
  horaCorta,
  obtenerCanal,
  type EntradaResponse,
} from "@/lib/colas";
import { ApiError } from "@/lib/api";
import { HojaFormulario } from "@/components/panel/HojaFormulario";
import {
  EditorFranjas,
  MAX_FRANJAS,
  errorDeFranja,
  horaFinInicial,
  type FranjaDraft,
} from "@/components/practicas/EditorFranjas";

export function HojaEditarFranjas({
  entrada,
  onCerrar,
  onExito,
}: {
  entrada: EntradaResponse;
  onCerrar: () => void;
  onExito: (actualizada: EntradaResponse) => void;
}) {
  const nextUid = useRef(entrada.franjas.length + 1);
  const [duracionMinutos, setDuracionMinutos] = useState(1);
  const [franjas, setFranjas] = useState<FranjaDraft[]>(() =>
    entrada.franjas.length > 0
      ? entrada.franjas.map((f, idx) => ({
          uid: idx + 1,
          diaSemana: f.diaSemana,
          horaInicio: horaCorta(f.horaInicio),
          horaFin: horaCorta(f.horaFin),
        }))
      : [{ uid: 1, diaSemana: "Lunes", horaInicio: "09:00", horaFin: "12:00" }],
  );
  const [intentoEnviar, setIntentoEnviar] = useState(false);
  const [enviando, setEnviando] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelado = false;
    obtenerCanal(entrada.canalId)
      .then((c) => {
        if (!cancelado && c.duracionMinutos > 0) setDuracionMinutos(c.duracionMinutos);
      })
      .catch(() => {
        // Si no se puede consultar el canal, el backend valida igual al guardar.
      });
    return () => {
      cancelado = true;
    };
  }, [entrada.canalId]);

  function actualizarFranja(uid: number, patch: Partial<Omit<FranjaDraft, "uid">>) {
    setFranjas((prev) => prev.map((f) => (f.uid === uid ? { ...f, ...patch } : f)));
  }

  function agregarFranja() {
    if (franjas.length >= MAX_FRANJAS) return;
    const usados = new Set(franjas.map((f) => f.diaSemana));
    const siguienteDia = DIAS_SEMANA.find((d) => !usados.has(d.valor))?.valor ?? "Lunes";
    const uid = nextUid.current++;
    setFranjas((prev) => [
      ...prev,
      {
        uid,
        diaSemana: siguienteDia,
        horaInicio: "09:00",
        horaFin: horaFinInicial(duracionMinutos),
      },
    ]);
  }

  function quitarFranja(uid: number) {
    if (franjas.length <= 1) return;
    setFranjas((prev) => prev.filter((f) => f.uid !== uid));
  }

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    setIntentoEnviar(true);
    setError(null);

    if (
      franjas.length === 0 ||
      franjas.length > MAX_FRANJAS ||
      franjas.some((f) => errorDeFranja(f, duracionMinutos) !== null)
    ) {
      setError("Revisá las franjas marcadas antes de guardar.");
      return;
    }

    setEnviando(true);
    try {
      const actualizada = await actualizarFranjasEntrada(entrada.id, {
        franjas: franjas.map((f) => ({
          diaSemana: f.diaSemana,
          horaInicio: aHoraBackend(f.horaInicio),
          horaFin: aHoraBackend(f.horaFin),
        })),
      });
      onExito(actualizada);
    } catch (err) {
      setError(
        err instanceof ApiError
          ? err.message
          : "No pudimos actualizar las franjas. Probá de nuevo.",
      );
      setEnviando(false);
    }
  }

  return (
    <HojaFormulario
      titulo="Editar franjas horarias"
      descripcion={`${entrada.canalNombre}. Cambiás tus horarios sin perder tu lugar en la cola.`}
      onCerrar={onCerrar}
      onSubmit={handleSubmit}
      enviando={enviando}
      enviar="Guardar franjas"
      error={error}
    >
      <EditorFranjas
        franjas={franjas}
        duracionMinutos={duracionMinutos}
        intentoEnviar={intentoEnviar}
        onActualizar={actualizarFranja}
        onAgregar={agregarFranja}
        onQuitar={quitarFranja}
      />
    </HojaFormulario>
  );
}
