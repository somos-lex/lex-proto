import type { Metadata } from "next";
import Link from "next/link";
import { listarDiagnosticosPublicos } from "@/lib/diagnosticos";
import { AperturaChip } from "./AperturaChip";
import { formatFechaHoraCortaAR } from "@/lib/fechas";
import { Chip } from "@/components/ds/Chip";
import { Aviso } from "@/components/ds/Aviso";
import { Vacio } from "@/components/ds/Estados";
import { clasesBoton } from "@/components/Boton";

export const metadata: Metadata = {
  title: "Diagnósticos — LEX",
  description:
    "Clases de diagnóstico de Odontología en la facultad. Anotate como paciente, sin costo.",
  openGraph: {
    title: "Diagnósticos — LEX",
    description:
      "Clases de diagnóstico de Odontología en la facultad. Anotate como paciente, sin costo.",
    siteName: "LEX",
    locale: "es_AR",
    type: "website",
  },
};

export default async function DiagnosticosPage() {
  let clases;
  try {
    clases = await listarDiagnosticosPublicos();
  } catch {
    return (
      <div className="mx-auto max-w-lex px-4 md:px-6 lg:px-8">
        <section className="pt-5 lg:pt-10">
          <h1 className="text-title-1-mobile lg:text-title-1">Diagnósticos</h1>
        </section>
        <div className="mt-6">
          <Aviso
            tono="danger"
            titulo="No pudimos cargar las clases."
            acciones={
              <Link href="/diagnosticos" className={clasesBoton({ variante: "secundario", tamano: "sm" })}>
                Reintentar
              </Link>
            }
          >
            Puede ser un problema de conexión. Probá de nuevo en un momento.
          </Aviso>
        </div>
      </div>
    );
  }

  const ordenadas = [...clases].sort(
    (a, b) => new Date(a.fechaHoraInicio).getTime() - new Date(b.fechaHoraInicio).getTime(),
  );

  return (
    <div className="mx-auto max-w-lex px-4 md:px-6 lg:px-8">
      <section aria-labelledby="t-diagnosticos" className="pt-5 lg:pt-10">
        <div className="flex flex-wrap items-center gap-2.5">
          <h1 id="t-diagnosticos" className="text-title-1-mobile lg:text-title-1">
            Diagnósticos
          </h1>
          <Chip tono="acento" icono="steth">
            Atención sin costo
          </Chip>
        </div>
        <p className="mt-2.5 max-w-[62ch] text-[17px] leading-[1.5] text-ink-2 lg:text-lead">
          Clases de diagnóstico de Odontología en la facultad. Te anotás como paciente, sin costo,
          y un equipo de estudiantes te atiende con supervisión docente.
        </p>
      </section>

      <section aria-label="Clases disponibles" className="mt-6">
        {ordenadas.length === 0 ? (
          <Vacio icono="calendar" titulo="No hay clases disponibles por ahora">
            Cuando la facultad publique nuevas clases de diagnóstico, las vas a ver acá.
          </Vacio>
        ) : (
          <ul className="overflow-hidden rounded-card bg-surface shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
                       {ordenadas.map((c) => {
              return (
                <li key={c.id} className="border-b border-line last:border-b-0">
                  <Link
                    href={`/diagnosticos/${c.id}`}
                    className="grid gap-2 px-4 py-4 no-underline transition-colors hover:bg-surface-2 md:px-5"
                  >
                    <div className="flex flex-wrap items-start justify-between gap-2">
                      <p className="text-[17px] font-semibold text-ink">{c.titulo}</p>
                      <AperturaChip clase={c} />
                    </div>
                    <p className="text-[15px] text-ink-2">
                      {formatFechaHoraCortaAR(c.fechaHoraInicio)} · {c.lugar}
                    </p>
                    <p className="text-[15px] text-ink-2">
                      {c.cupoLibre} {c.cupoLibre === 1 ? "lugar libre" : "lugares libres"}
                      {c.enEspera > 0 ? ` · ${c.enEspera} en espera` : ""}
                    </p>
                  </Link>
                </li>
              );
            })}
          </ul>
        )}
      </section>
    </div>
  );
}