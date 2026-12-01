import type { Metadata } from "next";
import Link from "next/link";
import { notFound } from "next/navigation";
import {
  mensajeConvenienciaCanal,
  obtenerCanal,
  resumenEsperaCanal,
} from "@/lib/colas";
import { ApiError } from "@/lib/api";
import { Icono } from "@/components/Icono";
import { Aviso } from "@/components/ds/Aviso";
import { Chip } from "@/components/ds/Chip";
import { ListaDatos } from "@/components/publico/Datos";
import { SinCostoBadge, TipoPacienteBadge } from "@/components/practicas/Badges";
import { ComoFuncionaCanales } from "@/components/practicas/CanalesLista";
import { CanalDetalleInteractivo } from "./CanalAnotacionPanel";

// Ficha pública de un canal de práctica del Banco de Turnos (Server Component).
// Muestra requisitos previos, duración, cuánta gente espera de cada lado y cómo
// funciona el emparejamiento, antes de abrir la hoja de anotación.

interface Props {
  params: Promise<{ id: string }>;
}

export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { id } = await params;
  const canalId = Number.parseInt(id, 10);
  if (Number.isNaN(canalId)) return {};

  try {
    const c = await obtenerCanal(canalId);
    const titulo = `${c.nombre} — ${c.materiaNombre} — Banco de Turnos — LEX`;
    const descripcion = `Canal sin costo de ${c.materiaNombre} (${c.carreraNombre}), duración ${c.duracionMinutos} min. Anotate con tus horarios en LEX.`;
    return {
      title: titulo,
      description: descripcion,
      openGraph: {
        title: titulo,
        description: descripcion,
        siteName: "LEX",
        locale: "es_AR",
        type: "website",
      },
    };
  } catch {
    return {};
  }
}

export default async function CanalPage({ params }: Props) {
  const { id } = await params;
  const canalId = Number.parseInt(id, 10);
  if (Number.isNaN(canalId)) notFound();

  let canal;
  try {
    canal = await obtenerCanal(canalId);
  } catch (err) {
    if (err instanceof ApiError && err.status === 404) notFound();
    throw err;
  }

  const conveniencia = mensajeConvenienciaCanal(
    canal.estudiantesEsperando,
    canal.pacientesEsperando,
  );
  const espera = resumenEsperaCanal(canal.estudiantesEsperando, canal.pacientesEsperando);

  return (
    <div>
      <div className="mx-auto max-w-lex px-4 md:px-6 lg:px-8">
        <nav aria-label="Estás en" className="mt-2 mb-2 flex items-center text-[15px] lg:mt-3 lg:mb-4">
          <ol className="flex min-w-0 items-center">
            <li className="flex items-center">
              <Link
                href="/practicas?tab=canales"
                className="-ml-2 inline-flex min-h-11 items-center gap-1 rounded-control px-2 text-ink-2 no-underline hover:text-ink"
              >
                <Icono nombre="chev-r" className="size-4 rotate-180 lg:hidden" />
                Canales
              </Link>
              <Icono nombre="chev-r" className="hidden size-4 text-ink-3 lg:block" />
            </li>
            <li aria-current="page" className="hidden min-w-0 truncate px-2 text-ink lg:block">
              {canal.nombre}
            </li>
          </ol>
        </nav>
      </div>

      <CanalDetalleInteractivo canal={canal}>
        <article className="min-w-0">
          <ul className="flex flex-wrap gap-2" aria-label="En breve">
            <li>
              <SinCostoBadge />
            </li>
            <li>
              <TipoPacienteBadge tipo={canal.tipoPaciente} />
            </li>
            <li>
              <Chip icono="clock">{canal.duracionMinutos} min</Chip>
            </li>
          </ul>

          <h1 className="mt-3.5 text-title-1-mobile text-balance lg:text-title-1">{canal.nombre}</h1>
          <p className="mt-1.5 text-[17px] text-ink-2">
            Canal de {canal.materiaNombre}, de {canal.carreraNombre}.
          </p>

          <section aria-labelledby="t-estado-cola" className="mt-7 rounded-card bg-surface p-4 shadow-[0_0_0_1px_var(--color-line)] md:p-5 dark:shadow-none">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h2 id="t-estado-cola" className="text-title-3 text-ink">
                Cómo está la cola ahora
              </h2>
              <Chip
                tono={conveniencia.tono}
                icono={
                  conveniencia.tono === "acento"
                    ? canal.estudiantesEsperando > canal.pacientesEsperando
                      ? "user"
                      : "cap"
                    : "clock"
                }
              >
                {conveniencia.etiqueta}
              </Chip>
            </div>
            <p className="mt-2.5 flex items-center gap-2 text-base font-semibold text-ink">
              <Icono nombre="users" className="size-5 text-ink-2" />
              {espera}
            </p>
            <p className="mt-1 text-[15px] leading-[1.45] text-ink-2">{conveniencia.detalle}</p>
          </section>

          <section aria-labelledby="t-detalles" className="mt-8">
            <h2 id="t-detalles" className="mb-3 text-title-2-mobile lg:text-title-2">
              Sobre este canal
            </h2>
            <ListaDatos
              className="gap-2.5 text-base"
              datos={[
                {
                  icono: "clock",
                  texto: `Duración del turno: ${canal.duracionMinutos} minutos`,
                },
                {
                  icono: "cap",
                  texto: `Materia: ${canal.materiaNombre} (${canal.carreraNombre})`,
                },
                {
                  icono: "steth",
                  texto: "Con supervisión docente de la cátedra",
                },
                {
                  icono: canal.tipoPaciente === "Animal" ? "paw" : "user",
                  texto: `El paciente es ${canal.tipoPaciente === "Animal" ? "una mascota" : "una persona"}`,
                },
              ]}
            />
          </section>

          <Aviso tono="info" titulo="Requisitos previos." className="mt-6">
            <span className="whitespace-pre-line">
              {canal.requisitosPrevios ?? "Este canal no tiene requisitos previos especiales."}
            </span>
          </Aviso>

          <div className="mt-9">
            <ComoFuncionaCanales />
          </div>
        </article>
      </CanalDetalleInteractivo>
    </div>
  );
}
