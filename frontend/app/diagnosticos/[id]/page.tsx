import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import { obtenerDiagnostico } from "@/lib/diagnosticos";
import { formatFechaHoraCortaAR } from "@/lib/fechas";
import { ApiError } from "@/lib/api";
import { Icono } from "@/components/Icono";
import { Aviso } from "@/components/ds/Aviso";
import { Chip } from "@/components/ds/Chip";
import { ListaDatos } from "@/components/publico/Datos";
import { DiagnosticoInscripcionPanel, DiagnosticoInscripcionHoja } from "./DiagnosticoInscripcionPanel";

interface Props {
  params: Promise<{ id: string }>;
}

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { id } = await params;
  const claseId = Number.parseInt(id, 10);
  if (Number.isNaN(claseId)) return {};
  try {
    const c = await obtenerDiagnostico(claseId);
    const titulo = `${c.titulo} — Diagnósticos — LEX`;
    const descripcion = `Clase de diagnóstico de ${c.carreraNombre} en ${c.lugar}. Anotate como paciente, sin costo.`;
    return {
      title: titulo,
      description: descripcion,
      openGraph: { title: titulo, description: descripcion, siteName: "LEX", locale: "es_AR", type: "website" },
    };
  } catch {
    return {};
  }
}

export default async function DiagnosticoPage({ params }: Props) {
  const { id } = await params;
  const claseId = Number.parseInt(id, 10);
  if (Number.isNaN(claseId)) notFound();

  let clase;
  try {
    clase = await obtenerDiagnostico(claseId);
  } catch (err) {
    if (err instanceof ApiError && err.status === 404) notFound();
    throw err;
  }

  const cerrada = !clase.inscripcionAbierta || clase.estado !== "Publicada";

  return (
    <div>
      <div className="mx-auto max-w-lex px-4 md:px-6 lg:px-8">
        <nav aria-label="Estás en" className="mt-2 mb-2 flex items-center text-[15px] lg:mt-3 lg:mb-4">
          <ol className="flex min-w-0 items-center">
            <li className="flex items-center">
              <Link
                href="/diagnosticos"
                className="-ml-2 inline-flex min-h-11 items-center gap-1 rounded-control px-2 text-ink-2 no-underline hover:text-ink"
              >
                <Icono nombre="chev-r" className="size-4 rotate-180 lg:hidden" />
                Diagnósticos
              </Link>
              <Icono nombre="chev-r" className="hidden size-4 text-ink-3 lg:block" />
            </li>
            <li aria-current="page" className="hidden min-w-0 truncate px-2 text-ink lg:block">
              {clase.titulo}
            </li>
          </ol>
        </nav>

        <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_384px] lg:items-start lg:gap-12">
          <article className="min-w-0">
            <ul className="flex flex-wrap gap-2" aria-label="En breve">
              <li>
                <Chip tono="acento" icono="steth">Atención sin costo</Chip>
              </li>
              <li>
                <Chip tono="neutro" icono="user">Solo personas</Chip>
              </li>
              <li>
                <Chip tono={clase.estado === "Publicada" ? "info" : "neutro"} icono="clock">
                  {clase.estado === "Publicada" ? "Publicada" : clase.estado === "Realizada" ? "Realizada" : "Cancelada"}
                </Chip>
              </li>
            </ul>

            <h1 className="mt-3.5 text-title-1-mobile text-balance lg:text-title-1">{clase.titulo}</h1>
            <p className="mt-1.5 text-[17px] text-ink-2">
              Clase de diagnóstico de {clase.carreraNombre}. Te atiende un equipo de estudiantes con supervisión docente.
            </p>

            <section aria-labelledby="t-cuando" className="mt-8">
              <h2 id="t-cuando" className="mb-3 text-title-2-mobile lg:text-title-2">
                Cuándo y dónde
              </h2>
              <ListaDatos
                className="gap-2.5 text-base"
                datos={[
                  { icono: "calendar", texto: formatFechaHoraCortaAR(clase.fechaHoraInicio) },
                  { icono: "pin", texto: clase.lugar },
                  { icono: "clock", texto: `Duración: ${clase.duracionMinutos} minutos` },
                  {
                    icono: "users",
                    texto: `${clase.cupoLibre} ${clase.cupoLibre === 1 ? "lugar libre" : "lugares libres"} de ${clase.cupo}${clase.enEspera > 0 ? ` · ${clase.enEspera} en espera` : ""}`,
                  },
                ]}
              />
            </section>

            {clase.indicaciones && (
              <Aviso tono="info" titulo="Indicaciones." className="mt-6">
                <span className="whitespace-pre-line">{clase.indicaciones}</span>
              </Aviso>
            )}

            <section aria-labelledby="t-como" className="mt-9">
              <h2 id="t-como" className="mb-3 text-title-2-mobile lg:text-title-2">
                Cómo funciona
              </h2>
              <ul className="grid gap-3 text-[16px] leading-[1.5] text-ink-2">
                <li className="flex gap-3">
                  <span className="mt-0.5 grid size-7 shrink-0 place-items-center rounded-full bg-accent-soft text-[14px] font-bold text-on-accent-soft">1</span>
                  <span>Te anotás con un paciente (persona). Si hay lugar, quedás anotado; si no, entrás en lista de espera.</span>
                </li>
                <li className="flex gap-3">
                  <span className="mt-0.5 grid size-7 shrink-0 place-items-center rounded-full bg-accent-soft text-[14px] font-bold text-on-accent-soft">2</span>
                  <span>Si quedás anotado, tenés que confirmar tu asistencia entre 72 y 24 horas antes de la clase.</span>
                </li>
                <li className="flex gap-3">
                  <span className="mt-0.5 grid size-7 shrink-0 place-items-center rounded-full bg-accent-soft text-[14px] font-bold text-on-accent-soft">3</span>
                  <span>Si alguien cancela y hay espera, el lugar se reasigna automáticamente.</span>
                </li>
              </ul>
            </section>

            {cerrada && (
              <Aviso tono="neutro" titulo="Esta clase no está recibiendo inscripciones." className="mt-6">
                Podés consultar los datos, pero no se puede anotar a nadie en este momento.
              </Aviso>
            )}
          </article>

          <DiagnosticoInscripcionPanel detalle={clase} />
        </div>
      </div>
      <DiagnosticoInscripcionHoja detalle={clase} />
    </div>
  );
}