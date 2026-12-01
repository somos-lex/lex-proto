import Link from "next/link";

// Pestañas del Banco de Turnos (/practicas): "Prácticas publicadas" (turnos con
// fecha fija) y "Canales" (colas de emparejamiento automático). Sigue el estilo del
// componente Segmentado del sistema de diseño.

export type TabBanco = "practicas" | "canales";

const TABS: { id: TabBanco; label: string; href: string }[] = [
  { id: "practicas", label: "Prácticas publicadas", href: "/practicas" },
  { id: "canales", label: "Canales", href: "/practicas?tab=canales" },
];

export function TabsBanco({ actual }: { actual: TabBanco }) {
  return (
    <nav aria-label="Vistas del Banco de Turnos" className="mt-5">
      <div className="flex w-max max-w-full gap-0.5 overflow-x-auto rounded-pill bg-surface-2 p-[3px] [scrollbar-width:none]">
        {TABS.map((t) => {
          const activa = t.id === actual;
          return (
            <Link
              key={t.id}
              href={t.href}
              replace
              scroll={false}
              aria-current={activa ? "page" : undefined}
              className={`flex min-h-11 shrink-0 items-center rounded-pill px-4 text-[15px] whitespace-nowrap no-underline transition-colors ${
                activa
                  ? "bg-surface font-[620] text-ink shadow-thumb dark:bg-surface-3"
                  : "font-[550] text-ink-2 hover:text-ink"
              }`}
            >
              {t.label}
            </Link>
          );
        })}
      </div>
    </nav>
  );
}
