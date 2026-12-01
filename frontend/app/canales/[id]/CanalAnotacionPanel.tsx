"use client";

// Panel interactivo de un canal (/canales/[id]):
//   - Aside fijo en escritorio y HojaAsomada abajo en mobile.
//   - Botón "Anotarme" que abre HojaAnotacion (HojaFormulario del sistema) o,
//     si no hay sesión en mobile, una Hoja con el acceso a ingresar/registrarse.
//   - Muestra la confirmación con horas en hora argentina (lib/fechas.ts) y un Toast.

import { useRef, useState, type ReactNode } from "react";
import Link from "next/link";
import { useAuth } from "@/contexts/AuthContext";
import { DIAS_SEMANA } from "@/lib/disponibilidad";
import { formatFechaHoraCortaAR } from "@/lib/fechas";
import {
  horaCorta,
  mensajeConvenienciaCanal,
  resumenEsperaCanal,
  type CanalResponse,
  type EntradaResponse,
} from "@/lib/colas";
import { Boton, clasesBoton } from "@/components/Boton";
import { Icono } from "@/components/Icono";
import { Aviso } from "@/components/ds/Aviso";
import { Esqueleto } from "@/components/ds/Estados";
import { Hoja, HojaAsomada } from "@/components/ds/Hoja";
import { SinCosto } from "@/components/ds/Precio";
import { Toast } from "@/components/ds/Toast";
import { HojaAnotacion } from "@/components/practicas/HojaAnotacion";

const NOMBRE_DIA = new Map(DIAS_SEMANA.map((d) => [d.valor, d.etiqueta]));

export function CanalDetalleInteractivo({
  canal,
  children,
}: {
  canal: CanalResponse;
  children: ReactNode;
}) {
  const { isAuthenticated, loading, identidad, roles } = useAuth();
  const [abierta, setAbierta] = useState(false);
  const [entradaCreada, setEntradaCreada] = useState<EntradaResponse | null>(null);
  const [toast, setToast] = useState<string | null>(null);
  const exitoRef = useRef<HTMLDivElement>(null);
  const exitoDesktopRef = useRef<HTMLDivElement>(null);

  const puedeEstudiante = Boolean(identidad?.esEstudiante || roles.includes("Estudiante"));
  const puedeCliente = roles.includes("Cliente");
  const puedeAnotarse = puedeEstudiante || puedeCliente;

  const estudiantes =
    canal.estudiantesEsperando + (entradaCreada?.lado === "Estudiante" ? 1 : 0);
  const pacientes =
    canal.pacientesEsperando + (entradaCreada?.lado === "Paciente" ? 1 : 0);
  const espera = resumenEsperaCanal(estudiantes, pacientes);
  const conveniencia = mensajeConvenienciaCanal(estudiantes, pacientes);
  const ruta = `/canales/${canal.id}`;

  function manejarExito(entrada: EntradaResponse) {
    setAbierta(false);
    setEntradaCreada(entrada);
    setToast(`Te anotaste en ${canal.nombre}. Te avisamos apenas haya una propuesta.`);
    requestAnimationFrame(() => {
      const mobile = exitoRef.current;
      const desktop = exitoDesktopRef.current;
      if (mobile && mobile.offsetParent !== null) mobile.focus();
      else desktop?.focus();
    });
  }

  let bloqueAccionDesktop: ReactNode;
  if (loading) {
    bloqueAccionDesktop = <Esqueleto className="h-12 w-full rounded-button" />;
  } else if (entradaCreada) {
    bloqueAccionDesktop = (
      <div ref={exitoDesktopRef} tabIndex={-1} className="outline-none">
        <ConfirmacionEntrada entrada={entradaCreada} />
      </div>
    );
  } else if (!isAuthenticated) {
    bloqueAccionDesktop = (
      <>
        <Link
          href={`/login?volver=${encodeURIComponent(ruta)}`}
          className={clasesBoton({ bloque: true })}
        >
          Ingresá para anotarte
        </Link>
        <p className="mt-2.5 text-[15px] text-ink-2">
          ¿No tenés cuenta?{" "}
          <Link href={`/registro?volver=${encodeURIComponent(ruta)}`} className="font-semibold">
            Creala
          </Link>{" "}
          y volvés acá para anotarte.
        </p>
      </>
    );
  } else if (!puedeAnotarse) {
    bloqueAccionDesktop = (
      <Aviso tono="neutro" titulo="Con esta cuenta no te podés anotar.">
        Para anotarte en un canal hace falta una cuenta de estudiante o de cliente.
      </Aviso>
    );
  } else {
    bloqueAccionDesktop = (
      <>
        <Boton
          bloque
          onClick={() => setAbierta(true)}
          aria-haspopup="dialog"
        >
          Anotarme
        </Boton>
        <p className="mt-2.5 text-[15px] leading-[1.45] text-ink-2">
          Cargás tus franjas semanales en hora de Argentina. Si te proponemos un horario, tenés 24 horas para aceptarlo.
        </p>
      </>
    );
  }

  return (
    <>
      <div className="mx-auto max-w-lex px-4 md:px-6 lg:px-8">
        <div className="grid gap-6 lg:grid-cols-[minmax(0,1fr)_384px] lg:items-start lg:gap-12">
          <div className="min-w-0">
            {children}
            {entradaCreada && (
              <div ref={exitoRef} tabIndex={-1} className="mt-6 outline-none lg:hidden">
                <ConfirmacionEntrada entrada={entradaCreada} />
              </div>
            )}
          </div>

          <aside
            aria-label="Anotarme en el canal"
            className="sticky top-23 hidden rounded-[24px] bg-surface p-6 shadow-float lg:block"
          >
            <SinCosto detalle="con supervisión docente" />
            <div className="mt-3 mb-5 grid gap-1 rounded-notice bg-surface-2 px-3.5 py-3">
              <p className="flex items-center gap-1.5 text-[15px] font-semibold text-ink">
                <Icono nombre="users" className="size-[18px] text-ink-2" />
                {espera}
              </p>
              <p className="text-[14px] leading-[1.4] text-ink-2">{conveniencia.etiqueta}</p>
            </div>
            {bloqueAccionDesktop}
          </aside>
        </div>
      </div>

      {!entradaCreada && (
        <HojaAsomada className="mt-8">
          <div className="min-w-0 flex-1">
            <SinCosto />
            <p className="mt-1 truncate text-[14px] text-ink-2">{espera}</p>
          </div>
          <Boton
            onClick={() => setAbierta(true)}
            aria-haspopup="dialog"
            className="min-w-37"
          >
            Anotarme
          </Boton>
        </HojaAsomada>
      )}

      {abierta && isAuthenticated && puedeAnotarse && (
        <HojaAnotacion
          canal={canal}
          onCerrar={() => setAbierta(false)}
          onExito={manejarExito}
        />
      )}

      {abierta && (!isAuthenticated || !puedeAnotarse) && (
        <Hoja
          abierto={abierta}
          onCerrar={() => setAbierta(false)}
          titulo={
            <>
              <span className="block text-[15px] font-normal text-ink-2">Anotarme</span>
              <span className="block text-title-2-mobile">{canal.nombre}</span>
            </>
          }
        >
          <SinCosto detalle="con supervisión docente" />
          <p className="mt-2 mb-5 text-[15px] text-ink-2">
            No se cobra nada. {conveniencia.detalle}
          </p>
          {loading ? (
            <Esqueleto className="h-13 w-full rounded-button" />
          ) : !isAuthenticated ? (
            <>
              <Link
                href={`/login?volver=${encodeURIComponent(ruta)}`}
                className={clasesBoton({ tamano: "lg", bloque: true })}
              >
                Ingresá para anotarte
              </Link>
              <p className="mt-2.5 text-[15px] text-ink-2">
                ¿No tenés cuenta?{" "}
                <Link href={`/registro?volver=${encodeURIComponent(ruta)}`} className="font-semibold">
                  Creala
                </Link>{" "}
                y volvés acá para anotarte.
              </p>
            </>
          ) : (
            <Aviso tono="neutro" titulo="Con esta cuenta no te podés anotar.">
              Para anotarte en un canal hace falta una cuenta de estudiante o de cliente.
            </Aviso>
          )}
        </Hoja>
      )}

      <Toast mensaje={toast} onCerrar={() => setToast(null)} />
    </>
  );
}

function ConfirmacionEntrada({ entrada }: { entrada: EntradaResponse }) {
  const franjasTexto = entrada.franjas
    .map(
      (f) =>
        `${NOMBRE_DIA.get(f.diaSemana) ?? f.diaSemana} ${horaCorta(f.horaInicio)}–${horaCorta(f.horaFin)}`,
    )
    .join(" · ");

  return (
    <Aviso tono="ok" titulo="Ya estás en la cola.">
      <div className="mt-1.5 grid gap-1.5 text-[15px]">
        <p>
          {entrada.lado === "Estudiante"
            ? `Anotado como estudiante · Lugar: ${entrada.lugar}`
            : `Anotado para ${entrada.pacienteNombre ?? "tu paciente"}`}
        </p>
        <p>
          <strong>Horarios:</strong> {franjasTexto} (hora de Argentina)
        </p>
        <p className="text-[14px]">
          Vigente hasta el {formatFechaHoraCortaAR(entrada.venceEn)} (hora de Argentina). Cuando encontremos coincidencia,
          te proponemos un turno y tenés 24 horas para aceptarlo.
        </p>
      </div>
    </Aviso>
  );
}
