"use client";

import { useEffect, useState, type ReactNode } from "react";
import Link from "next/link";
import { useAuth } from "@/contexts/AuthContext";
import { listarMisPacientes, type PacienteResponse } from "@/lib/pacientes";
import {
  inscribirPacienteEnDiagnostico,
  type DiagnosticoResponse,
  type InscripcionDiagnosticoResponse,
} from "@/lib/diagnosticos";
import { ApiError } from "@/lib/api";
import { Boton, clasesBoton } from "@/components/Boton";
import { Icono } from "@/components/Icono";
import { Field, Select } from "@/components/ui";
import { Aviso } from "@/components/ds/Aviso";
import { Esqueleto } from "@/components/ds/Estados";
import { Hoja, HojaAsomada } from "@/components/ds/Hoja";
import { SinCosto } from "@/components/ds/Precio";

interface Props {
  detalle: DiagnosticoResponse;
}

export function DiagnosticoInscripcionPanel({ detalle }: Props) {
  return (
    <aside aria-label="Anotarme" className="sticky top-23 hidden rounded-[24px] bg-surface p-6 shadow-float lg:block">
      <ContenidoInscripcion detalle={detalle} prefijo="a" />
    </aside>
  );
}

export function DiagnosticoInscripcionHoja({ detalle }: Props) {
  const [abierta, setAbierta] = useState(false);
  const cerrada = !detalle.inscripcionAbierta || detalle.estado !== "Publicada";
  return (
    <>
      <HojaAsomada className="mt-8">
        <div className="min-w-0 flex-1">
          <SinCosto />
          <p className="mt-1 flex items-center gap-1.5 text-[14px] text-ink-2">
            <Icono nombre="steth" className="size-4 text-ink-3" />
            Con supervisión docente
          </p>
        </div>
        <Boton
          onClick={() => setAbierta(true)}
          aria-haspopup="dialog"
          className="min-w-45"
          disabled={cerrada}
        >
          Anotar a un paciente
        </Boton>
      </HojaAsomada>
      <Hoja
        abierto={abierta}
        onCerrar={() => setAbierta(false)}
        titulo={
          <>
            <span className="block text-[15px] font-normal text-ink-2">Inscripción</span>
            <span className="block text-title-2-mobile">{detalle.titulo}</span>
          </>
        }
      >
        <ContenidoInscripcion detalle={detalle} enHoja prefijo="h" />
      </Hoja>
    </>
  );
}

function ContenidoInscripcion({ detalle, enHoja = false, prefijo }: Props & { enHoja?: boolean; prefijo: string }) {
  const { isAuthenticated, loading, roles } = useAuth();
  const ruta = `/diagnosticos/${detalle.id}`;
  const tamano = enHoja ? "lg" : "md";

  let cuerpo: ReactNode;
  if (loading) {
    cuerpo = <Esqueleto className="h-13 w-full rounded-button" />;
  } else if (!detalle.inscripcionAbierta || detalle.estado !== "Publicada") {
    cuerpo = (
      <Aviso tono="neutro" titulo="La inscripción no está disponible.">
        Esta clase no está recibiendo inscripciones en este momento.
      </Aviso>
    );
  } else if (!isAuthenticated) {
    cuerpo = (
      <>
        <Link href={`/login?volver=${encodeURIComponent(ruta)}`} className={clasesBoton({ tamano, bloque: true })}>
          Ingresá para anotar a un paciente
        </Link>
        <p className="mt-2.5 text-[15px] text-ink-2">
          ¿No tenés cuenta?{" "}
          <Link href={`/registro?volver=${encodeURIComponent(ruta)}`} className="font-medium">
            Creala
          </Link>{" "}
          y volvé acá para anotarte.
        </p>
      </>
    );
  } else if (!roles.includes("Cliente")) {
    cuerpo = (
      <Aviso tono="neutro" titulo="Con esta cuenta no te podés inscribir.">
        Para anotar a un paciente hace falta una cuenta de cliente.
      </Aviso>
    );
  } else {
    cuerpo = <FormularioInscripcion detalle={detalle} tamano={tamano} prefijo={prefijo} />;
  }

  return (
    <>
      <SinCosto detalle="con supervisión docente" />
      <p className="mt-2 mb-5 text-[15px] text-ink-2">No se cobra nada. La atención es en la facultad.</p>
      {cuerpo}
    </>
  );
}

function FormularioInscripcion({ detalle, tamano, prefijo }: { detalle: DiagnosticoResponse; tamano: "md" | "lg"; prefijo: string }) {
  const [pacientes, setPacientes] = useState<PacienteResponse[] | null>(null);
  const [pacienteId, setPacienteId] = useState(0);
  const [enviando, setEnviando] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [resultado, setResultado] = useState<InscripcionDiagnosticoResponse | null>(null);

  useEffect(() => {
    let cancelado = false;
    listarMisPacientes()
      .then((data) => {
        if (!cancelado) setPacientes(data);
      })
      .catch(() => {
        if (!cancelado) setPacientes([]);
      });
    return () => {
      cancelado = true;
    };
  }, []);

  const humanos = (pacientes ?? []).filter((p) => p.tipo === "Humano");

  async function inscribir() {
    if (pacienteId <= 0 || enviando) return;
    setEnviando(true);
    setError(null);
    try {
      const res = await inscribirPacienteEnDiagnostico(detalle.id, pacienteId);
      setResultado(res);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No pudimos completar la inscripción. Probá de nuevo.");
    } finally {
      setEnviando(false);
    }
  }

  if (resultado) {
    let titulo = "Anotado";
    let detalleMsg = "El paciente quedó anotado en la clase.";
    if (resultado.estado === "EnEspera") {
      titulo = `En lista de espera${resultado.posicionEnEspera ? `, lugar ${resultado.posicionEnEspera}` : ""}`;
      detalleMsg = "Si se libera un lugar, la inscripción se actualiza automáticamente.";
    } else if (resultado.estado === "Confirmada") {
      titulo = "Confirmaste tu asistencia";
      detalleMsg = "La asistencia quedó confirmada para esta clase.";
    }
    return (
      <Aviso tono="ok" titulo={titulo}>
        {detalleMsg}
      </Aviso>
    );
  }

  return (
    <div className="grid gap-5">
      <div className="grid gap-2.5">
        {pacientes === null ? (
          <Esqueleto className="h-12 w-full rounded-control" />
        ) : humanos.length > 0 ? (
          <Field label="Paciente (persona)" htmlFor={`${prefijo}-paciente-diagnostico`}>
            <Select
              id={`${prefijo}-paciente-diagnostico`}
              value={pacienteId}
              onChange={(e) => setPacienteId(Number(e.target.value))}
            >
              <option value={0}>Elegí un paciente</option>
              {humanos.map((pa) => (
                <option key={pa.id} value={pa.id}>
                  {pa.nombreCompleto}
                </option>
              ))}
            </Select>
          </Field>
        ) : (
          <Aviso
            tono="neutro"
            titulo="Todavía no cargaste una persona."
            acciones={
              <Link href="/panel/pacientes" className={clasesBoton({ variante: "secundario", tamano: "sm" })}>
                Ir a Personas y mascotas
              </Link>
            }
          >
            Para anotarte en un diagnóstico necesitás tener un paciente persona cargado.
          </Aviso>
        )}
      </div>

      <div>
        <Boton
          tamano={tamano}
          bloque
          onClick={inscribir}
          aria-disabled={pacienteId <= 0 || enviando || undefined}
          aria-busy={enviando || undefined}
        >
          {enviando && (
            <span aria-hidden="true" className="size-[18px] animate-spin rounded-full border-2 border-current border-r-transparent motion-reduce:animate-none" />
          )}
          {enviando ? "Anotando⬦" : "Anotar a un paciente"}
        </Boton>
        <p className="mt-2.5 text-[15px] text-ink-2">
          {pacienteId <= 0
            ? "Elegí a la persona que va a ir a la clase."
            : "Te anotás sin costo. Si no podés ir, vas a poder cancelar después desde tu panel."}
        </p>
        {error && (
          <Aviso tono="danger" className="mt-3">
            {error}
          </Aviso>
        )}
      </div>
    </div>
  );
}
