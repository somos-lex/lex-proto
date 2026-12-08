"use client";

import { Boton } from "@/components/Boton";

/** Controles de paginación con "X–Y de Z" y Anterior/Siguiente, de 44 px. */
export function Paginador({
  pagina,
  tamano,
  total,
  onCambiarPagina,
}: {
  pagina: number;
  tamano: number;
  total: number;
  onCambiarPagina: (pagina: number) => void;
}) {
  if (total === 0) return null;
  const totalPaginas = Math.max(1, Math.ceil(total / tamano));
  const desde = (pagina - 1) * tamano + 1;
  const hasta = Math.min(pagina * tamano, total);

  return (
    <div className="flex flex-wrap items-center justify-between gap-3 px-1 pt-3">
      <p className="text-[14px] text-ink-2">
        {desde}–{hasta} de {total}
      </p>
      <div className="flex gap-2">
        <Boton
          variante="secundario"
          tamano="sm"
          disabled={pagina <= 1}
          onClick={() => onCambiarPagina(pagina - 1)}
        >
          Anterior
        </Boton>
        <Boton
          variante="secundario"
          tamano="sm"
          disabled={pagina >= totalPaginas}
          onClick={() => onCambiarPagina(pagina + 1)}
        >
          Siguiente
        </Boton>
      </div>
    </div>
  );
}
