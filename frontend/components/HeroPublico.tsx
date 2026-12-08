import Link from "next/link";
import { Icono } from "@/components/Icono";
import { clasesBoton } from "@/components/Boton";
import { Fila, Grupo } from "@/components/ds/Lista";
import { urlCatalogo } from "@/components/FiltrosVertical";
import { VERTICALES } from "@/components/publico/presentacion";
import { CLASES_TESELA, ContenidoTesela } from "@/components/publico/TeselaAccion";
import { TeselaEstudiante } from "@/components/publico/TeselaEstudiante";
import type { TipoServicio } from "@/lib/servicios";

// Cabecera de la home (D3 + manual de marca): el hero es una franja de marca a
// todo el ancho (titular y acción en blanco/lima, la garantía en una tarjeta
// blanca adentro); debajo, fuera de la franja, el hub con los tres caminos.
// Regla del manual: una sola acción llena (lima) por pantalla, y acá ya la
// tiene el hero, así que las tres teselas del hub van en superficie neutra.

const ICONO_VERTICAL: Record<TipoServicio, "briefcase" | "cap" | "steth"> = {
  ProyectoCerrado: "briefcase",
  Clase: "cap",
  Salud: "steth",
};

// Los colores de vertical solo viven en los accesos y en las portadas.
const TINTE_VERTICAL: Record<TipoServicio, string> = {
  ProyectoCerrado: "bg-v-proyecto-soft text-v-proyecto",
  Clase: "bg-v-clases-soft text-v-clases",
  Salud: "bg-v-salud-soft text-v-salud",
};

export default function HeroPublico() {
  return (
    <>
      <section aria-labelledby="titulo-home" className="relative overflow-hidden bg-brand text-on-brand">
        {/* Manchas decorativas en brand-soft: recortadas por el borde de la franja, nunca tapan texto. */}
        <div aria-hidden="true" className="pointer-events-none absolute -top-28 -right-16 size-72 rounded-full bg-brand-soft opacity-70 lg:-top-36 lg:-right-20 lg:size-96" />
        <div aria-hidden="true" className="pointer-events-none absolute right-28 -bottom-28 size-44 rounded-full bg-brand-soft opacity-45 lg:right-40 lg:size-56" />

        <div className="relative mx-auto grid max-w-lex gap-7 px-4 pt-8 pb-9 md:px-6 lg:grid-cols-[minmax(0,1.3fr)_minmax(0,1fr)] lg:items-end lg:gap-x-16 lg:gap-y-9 lg:px-8 lg:pt-14 lg:pb-12">
          <div className="grid gap-3.5">
            <h1 id="titulo-home" className="text-display-mobile text-balance lg:text-display">
              Estudiantes universitarios del NEA, con la carrera <em className="text-accent not-italic">verificada.</em>
            </h1>
            <p className="max-w-[62ch] text-[17px] leading-[1.5] text-on-brand/85 lg:text-lead">
              Contratá proyectos, clases o atención de salud supervisada, con pago protegido. O atendete sin costo en
              el Banco de Turnos.
            </p>
            {/* --color-focus pasa a on-brand acá: el azul de marca (el anillo por
                defecto) queda invisible sobre la franja del mismo color. */}
            <div className="mt-1 flex flex-wrap gap-3 [--color-focus:var(--color-on-brand)]">
              <Link href="#servicios" className={clasesBoton({ variante: "primario" })}>
                Contratar un servicio
              </Link>
              <Link href="/practicas" className={clasesBoton({ variante: "sobreMarca" })}>
                Atenderme sin costo
              </Link>
            </div>
          </div>

          <Grupo>
            <Fila
              icono="id"
              tonoTesela="ok"
              titulo="Carrera verificada por LEX"
              descripcion="Antes de publicar, cada estudiante carga su constancia de alumno regular y un admin de LEX la revisa."
            />
            <Fila
              icono="shield"
              titulo="Pago protegido"
              descripcion="LEX guarda tu pago y se lo pasa al estudiante a medida que cumple. Si no acepta el trabajo, te lo devolvemos."
            />
          </Grupo>
        </div>
      </section>

      <div className="mx-auto max-w-lex px-4 pt-7 md:px-6 lg:px-8 lg:pt-9">
        <h2 className="mx-1 mb-2 text-[15px] font-medium text-ink-2">
          ¿Qué venís a hacer?
        </h2>
        <ul className="grid gap-2.5 lg:grid-cols-[minmax(0,1.25fr)_minmax(0,1fr)_minmax(0,1fr)] lg:gap-4">
          <li>
            <TeselaContratar />
          </li>
          <li>
            <Link href="/practicas" className={CLASES_TESELA}>
              <ContenidoTesela
                icono="calendar"
                tono="acento"
                titulo="Atenderme sin costo"
                descripcion="Banco de Turnos: te atienden en la cátedra, con supervisión docente"
              />
            </Link>
          </li>
          <li>
            <TeselaEstudiante />
          </li>
        </ul>
      </div>
    </>
  );
}

// El hero ya tiene la única acción llena (lima) de la pantalla, así que esta
// tesela queda en superficie neutra, como sus hermanas. El link cubre la
// tesela con su ::after y el foco se dibuja afuera, sobre el fondo. Los
// accesos a las verticales quedan por encima.
function TeselaContratar() {
  return (
    <div className="relative flex h-full min-h-19 flex-col justify-center gap-2.5 rounded-card bg-surface py-3 pr-3.5 pl-3 text-ink shadow-[0_0_0_1px_var(--color-line)] has-[a.tesela-principal:hover]:bg-surface-2 lg:min-h-26 lg:p-5 dark:shadow-none">
      <Link
        href="#servicios"
        className="tesela-principal flex items-center gap-3.5 text-ink no-underline after:absolute after:inset-0 after:rounded-card focus-visible:outline-none"
      >
        <span className="grid size-11 shrink-0 place-items-center rounded-control bg-accent-soft text-on-accent-soft">
          <Icono nombre="compass" className="size-6" />
        </span>
        <span className="min-w-0 flex-1">
          <span className="block text-title-3">Contratar un servicio</span>
          <span className="block text-[15px] leading-[1.4] text-ink-2">Proyectos, clases y salud supervisada</span>
        </span>
        <Icono nombre="chev-r" className="size-5.5 text-ink-3" />
      </Link>
      <div className="relative z-10 flex flex-wrap gap-2">
        {VERTICALES.map((v) => (
          <Link
            key={v.tipo}
            href={urlCatalogo(v.tipo)}
            className="inline-flex min-h-11 items-center gap-2 rounded-pill bg-surface-2 pr-3.5 pl-1.5 text-[15px] font-medium text-ink no-underline hover:bg-surface-3"
          >
            <span className={`grid size-8 place-items-center rounded-pill ${TINTE_VERTICAL[v.tipo]}`}>
              <Icono nombre={ICONO_VERTICAL[v.tipo]} className="size-[18px]" />
            </span>
            {v.acceso}
          </Link>
        ))}
      </div>
    </div>
  );
}

