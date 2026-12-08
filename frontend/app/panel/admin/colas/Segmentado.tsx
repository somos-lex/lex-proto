"use client";

// Control "Segmentado" del sistema de diseño, pero por estado (no por URL): un
// grupo de botones que cambian qué se ve en la misma pantalla, cada uno con
// aria-pressed. Mismo estilo visual que el Segmentado de filtros (FiltroEstado,
// TabsBanco), que son links porque cambian de vista; acá cambian un valor.

export interface OpcionSegmentado<T extends string | number> {
  valor: T;
  etiqueta: string;
}

export function Segmentado<T extends string | number>({
  opciones,
  valor,
  onCambiar,
  etiqueta,
}: {
  opciones: OpcionSegmentado<T>[];
  valor: T;
  onCambiar: (valor: T) => void;
  etiqueta: string;
}) {
  return (
    <div
      role="group"
      aria-label={etiqueta}
      className="flex w-max max-w-full gap-0.5 overflow-x-auto rounded-pill bg-surface-2 p-[3px] [scrollbar-width:none]"
    >
      {opciones.map((o) => {
        const activa = o.valor === valor;
        return (
          <button
            key={o.valor}
            type="button"
            aria-pressed={activa}
            onClick={() => onCambiar(o.valor)}
            className={`flex min-h-11 shrink-0 items-center rounded-pill px-4 text-[15px] whitespace-nowrap transition-colors ${
              activa
                ? "bg-surface font-[620] text-ink shadow-thumb dark:bg-surface-3"
                : "font-[550] text-ink-2 hover:text-ink"
            }`}
          >
            {o.etiqueta}
          </button>
        );
      })}
    </div>
  );
}
