"use client";

// Filtro por canal (selector) y usuario (id numérico) compartido por Plantones
// y Suspensiones. No hay buscador de personas en el backend: se filtra por id.

import { useId, useState, type FormEvent } from "react";
import type { CanalResponse } from "@/lib/colas";
import { Boton } from "@/components/Boton";
import { Field, Input, Select } from "@/components/ui";

export function FiltroCanalUsuario({
  canales,
  canalId,
  usuarioId,
  onAplicar,
}: {
  canales: CanalResponse[];
  canalId: number | undefined;
  usuarioId: number | undefined;
  onAplicar: (filtros: { canalId?: number; usuarioId?: number }) => void;
}) {
  const [canalElegido, setCanalElegido] = useState(canalId ? String(canalId) : "");
  const [usuarioTexto, setUsuarioTexto] = useState(usuarioId ? String(usuarioId) : "");
  const idCanal = useId();
  const idUsuario = useId();

  function aplicar(e: FormEvent) {
    e.preventDefault();
    const usuario = usuarioTexto.trim() ? Number(usuarioTexto.trim()) : undefined;
    onAplicar({
      canalId: canalElegido ? Number(canalElegido) : undefined,
      usuarioId: usuario && !Number.isNaN(usuario) ? usuario : undefined,
    });
  }

  function limpiar() {
    setCanalElegido("");
    setUsuarioTexto("");
    onAplicar({});
  }

  const hayFiltros = Boolean(canalId || usuarioId);

  return (
    <form onSubmit={aplicar} className="flex flex-wrap items-end gap-3">
      <div className="w-full max-w-[260px] sm:w-56">
        <Field label="Canal" htmlFor={idCanal}>
          <Select id={idCanal} value={canalElegido} onChange={(e) => setCanalElegido(e.target.value)}>
            <option value="">Todos los canales</option>
            {canales.map((c) => (
              <option key={c.id} value={c.id}>
                {c.nombre}
              </option>
            ))}
          </Select>
        </Field>
      </div>
      <div className="w-full max-w-[180px] sm:w-40">
        <Field label="Id de usuario" htmlFor={idUsuario}>
          <Input
            id={idUsuario}
            type="number"
            inputMode="numeric"
            min={1}
            placeholder="Ej. 20"
            value={usuarioTexto}
            onChange={(e) => setUsuarioTexto(e.target.value)}
          />
        </Field>
      </div>
      <div className="flex gap-2 pb-0.5">
        <Boton type="submit" variante="secundario" tamano="md">
          Filtrar
        </Boton>
        {hayFiltros && (
          <Boton type="button" variante="texto" tamano="md" onClick={limpiar}>
            Limpiar
          </Boton>
        )}
      </div>
    </form>
  );
}
