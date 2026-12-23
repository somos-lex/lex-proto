"use client";

import { useAhora } from "@/lib/useAhora";
import { Chip } from "@/components/ds/Chip";
import { textoAperturaClase, type DiagnosticoResponse } from "@/lib/diagnosticos";

export function AperturaChip({ clase }: { clase: DiagnosticoResponse }) {
  const ahora = useAhora();

  // SSR/hidratación: snapshot estable (sin Date.now). Se corrige apenas monta.
  // Si la API ya marca la inscripción como abierta, lo mostramos; si no, mostramos
  // "Cerrada" como fallback neutro hasta tener la hora del cliente.
  if (ahora == null) {
    const abierta = clase.inscripcionAbierta && clase.estado === "Publicada";
    return (
      <Chip tono={abierta ? "ok" : "neutro"} icono={abierta ? "check-circle" : "clock"}>
        {abierta ? "Abierta" : "Cerrada"}
      </Chip>
    );
  }

  const apertura = textoAperturaClase(clase, ahora);
  const abierta = apertura === "Abierta";
  const tono = abierta ? "ok" : apertura.startsWith("Abre el") ? "info" : "neutro";

  return (
    <Chip tono={tono} icono={abierta ? "check-circle" : "clock"}>
      {apertura}
    </Chip>
  );
}