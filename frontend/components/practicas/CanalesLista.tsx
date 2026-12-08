import Link from "next/link";
import {
  mensajeConvenienciaCanal,
  resumenEsperaCanal,
  type CanalResponse,
} from "@/lib/colas";
import { clasesBoton } from "@/components/Boton";
import { Icono } from "@/components/Icono";
import { Chip } from "@/components/ds/Chip";
import { Vacio } from "@/components/ds/Estados";
import { Field, Select } from "@/components/ui";
import { SinCostoBadge, TipoPacienteBadge } from "@/components/practicas/Badges";
import { Pasos } from "@/components/publico/Datos";

// Lista de canales del Banco de Turnos y explicación de cómo funciona la cola.
// Muestra cuánta gente espera de cada lado y deja claro qué lado conviene.

export const PASOS_COLAS = [
  {
    titulo: "Te anotás con tus horarios",
    descripcion:
      "Elegís los días y las franjas horarias de la semana en que podés ir, como estudiante o con tu paciente.",
  },
  {
    titulo: "Te proponemos un horario",
    descripcion:
      "Cuando hay alguien del otro lado con franjas compatibles, el sistema arma una propuesta con anticipación.",
  },
  {
    titulo: "Tenés 24 horas para aceptar",
    descripcion:
      "Si las dos partes aceptan dentro de las 24 horas y reconfirman antes del turno, la práctica queda confirmada.",
  },
];

export function ComoFuncionaCanales({ nivel = "h2" }: { nivel?: "h2" | "h3" }) {
  const H = nivel;
  return (
    <section aria-labelledby="t-como-funciona-canales">
      <H id="t-como-funciona-canales" className="mb-2 text-title-2-mobile lg:text-title-2">
        Cómo funcionan los canales
      </H>
      <Pasos pasos={PASOS_COLAS} />
    </section>
  );
}

export function CanalesLista({
  canales,
  carreras,
  carreraId,
}: {
  canales: CanalResponse[];
  carreras: [number, string][];
  carreraId?: number;
}) {
  const hayFiltro = carreraId !== undefined;

  if (canales.length === 0 && !hayFiltro) {
    return (
      <Vacio
        icono="calendar"
        titulo="Todavía no hay canales activos"
        acciones={
          <Link href="/practicas" className={clasesBoton({ variante: "secundario", tamano: "sm" })}>
            Ver prácticas publicadas
          </Link>
        }
      >
        Cuando se habiliten canales por materia, vas a poder anotarte con tus horarios para que te emparejemos automáticamente.
      </Vacio>
    );
  }

  const resumen =
    canales.length === 0
      ? "Ningún canal para esa carrera"
      : `${canales.length} ${canales.length === 1 ? "canal activo" : "canales activos"}`;

  // Agrupar por carrera para ordenar el catálogo de un vistazo.
  const porCarrera = new Map<string, CanalResponse[]>();
  for (const c of canales) {
    const lista = porCarrera.get(c.carreraNombre) ?? [];
    lista.push(c);
    porCarrera.set(c.carreraNombre, lista);
  }

  return (
    <div className="grid gap-4">
      {carreras.length > 1 || hayFiltro ? (
        <form
          method="get"
          action="/practicas"
          aria-label="Filtrar canales por carrera"
          className="flex flex-wrap items-end gap-3 rounded-card bg-surface px-4 py-4 shadow-[0_0_0_1px_var(--color-line)] md:px-5 dark:shadow-none"
        >
          <input type="hidden" name="tab" value="canales" />
          <div className="min-w-[220px] flex-1">
            <Field label="Carrera" htmlFor="canales-carrera">
              <Select id="canales-carrera" name="carreraId" defaultValue={carreraId ?? ""}>
                <option value="">Todas las carreras</option>
                {carreras.map(([id, nombre]) => (
                  <option key={id} value={id}>
                    {nombre}
                  </option>
                ))}
              </Select>
            </Field>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <button type="submit" className={clasesBoton({ variante: "tonal", tamano: "md" })}>
              <Icono nombre="filter" />
              Filtrar
            </button>
            {hayFiltro && (
              <Link
                href="/practicas?tab=canales"
                className={clasesBoton({ variante: "fantasma", tamano: "md" })}
              >
                Limpiar
              </Link>
            )}
          </div>
          <p className="w-full text-[15px] text-ink-2 sm:ml-auto sm:w-auto sm:pb-2.5">{resumen}</p>
        </form>
      ) : (
        <p className="px-1 text-[15px] text-ink-2">{resumen}</p>
      )}

      {canales.length === 0 ? (
        <Vacio
          icono="filter"
          titulo="No hay canales activos en esa carrera"
          acciones={
            <Link href="/practicas?tab=canales" className={clasesBoton({ variante: "secundario", tamano: "sm" })}>
              Ver todos los canales
            </Link>
          }
        >
          Probá seleccionando otra carrera o mirá los turnos con fecha fija en Prácticas publicadas.
        </Vacio>
      ) : (
        <div className="grid gap-6">
          {[...porCarrera].map(([carreraNombre, lista]) => (
            <section key={carreraNombre} aria-labelledby={`carrera-${lista[0].carreraId}`}>
              <h2
                id={`carrera-${lista[0].carreraId}`}
                className="px-1 pb-2 text-[15px] font-bold text-ink-2"
              >
                {carreraNombre}
              </h2>
              <ul className="overflow-hidden rounded-card bg-surface shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
                {lista.map((canal) => (
                  <CanalFila key={canal.id} canal={canal} />
                ))}
              </ul>
            </section>
          ))}
        </div>
      )}
    </div>
  );
}

function CanalFila({ canal }: { canal: CanalResponse }) {
  const conveniencia = mensajeConvenienciaCanal(
    canal.estudiantesEsperando,
    canal.pacientesEsperando,
  );
  const espera = resumenEsperaCanal(canal.estudiantesEsperando, canal.pacientesEsperando);

  return (
    <li className="relative grid gap-4 p-4 before:absolute before:top-0 before:right-0 before:left-4 before:h-px before:bg-line first:before:hidden lg:grid-cols-[minmax(0,1fr)_auto] lg:items-center lg:gap-6 lg:p-5">
      <div className="grid min-w-0 gap-2.5">
        <div className="flex flex-wrap items-center gap-2">
          <SinCostoBadge />
          <TipoPacienteBadge tipo={canal.tipoPaciente} />
          <Chip icono="clock">{canal.duracionMinutos} min</Chip>
        </div>

        <div>
          <h3 className="text-title-3 text-ink">{canal.nombre}</h3>
          <p className="mt-0.5 text-[15px] text-ink-2">{canal.materiaNombre}</p>
        </div>

        <div className="grid gap-1 rounded-notice bg-surface-2 px-3.5 py-2.5">
          <div className="flex flex-wrap items-center gap-x-2.5 gap-y-1">
            <span className="inline-flex items-center gap-1.5 text-[15px] font-medium text-ink">
              <Icono nombre="users" className="size-[18px] text-ink-2" />
              {espera}
            </span>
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
          <p className="text-[14px] leading-[1.45] text-ink-2">{conveniencia.detalle}</p>
        </div>

        {canal.requisitosPrevios && (
          <p className="flex items-start gap-2 text-[14px] leading-[1.4] text-ink-2">
            <Icono nombre="info" className="mt-0.5 size-4 shrink-0 text-ink-3" />
            <span className="line-clamp-2">{canal.requisitosPrevios}</span>
          </p>
        )}
      </div>

      <div className="flex items-center justify-end lg:justify-self-end">
        <Link
          href={`/canales/${canal.id}`}
          aria-label={`Ver y anotarme en ${canal.nombre}, ${canal.materiaNombre}`}
          // Lima solo donde hay un lado con prioridad real (conveniencia "acento"):
          // si no, es una de varias filas parejas y la acción llena se repetiría
          // sin decir nada (regla del manual: una sola acción llena por pantalla).
          className={clasesBoton({
            variante: conveniencia.tono === "acento" ? "primario" : "secundario",
            tamano: "sm",
            className: "w-full sm:w-auto",
          })}
        >
          Ver y anotarme
        </Link>
      </div>
    </li>
  );
}
