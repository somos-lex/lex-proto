"use client";

// Hoja de anotación en un canal de práctica (HojaFormulario del sistema).
// Permite editar franjas semanales (1 a 14, en hora de Argentina) y completar
// los datos según el rol: lugar de atención (Estudiante) o elección del
// paciente + aceptación de requisitos previos (Cliente).

import { useEffect, useRef, useState, type FormEvent } from "react";
import { useAuth } from "@/contexts/AuthContext";
import { DIAS_SEMANA } from "@/lib/disponibilidad";
import { listarMisPacientes, type PacienteResponse } from "@/lib/pacientes";
import {
  aHoraBackend,
  anotarseComoEstudiante,
  anotarseComoPaciente,
  esErrorSuspension,
  type CanalResponse,
  type EntradaResponse,
  type LadoEntradaCola,
} from "@/lib/colas";
import { ApiError } from "@/lib/api";
import { Boton } from "@/components/Boton";
import { Icono } from "@/components/Icono";
import { Esqueleto } from "@/components/ds/Estados";
import { HojaFormulario } from "@/components/panel/HojaFormulario";
import { PacienteForm } from "@/components/PacienteForm";
import {
  EditorFranjas,
  MAX_FRANJAS,
  errorDeFranja,
  horaFinInicial,
  type FranjaDraft,
} from "@/components/practicas/EditorFranjas";
import { Field, Input, Select } from "@/components/ui";

export function HojaAnotacion({
  canal,
  onCerrar,
  onExito,
}: {
  canal: CanalResponse;
  onCerrar: () => void;
  onExito: (entrada: EntradaResponse) => void;
}) {
  const { identidad, roles, vistaActiva } = useAuth();
  const puedeEstudiante = Boolean(identidad?.esEstudiante || roles.includes("Estudiante"));
  const puedeCliente = roles.includes("Cliente");

  const [lado, setLado] = useState<LadoEntradaCola>(() => {
    if (puedeEstudiante && puedeCliente) {
      return vistaActiva === "Cliente" ? "Paciente" : "Estudiante";
    }
    return puedeEstudiante ? "Estudiante" : "Paciente";
  });

  const nextUid = useRef(2);
  const [franjas, setFranjas] = useState<FranjaDraft[]>(() => [
    {
      uid: 1,
      diaSemana: "Lunes",
      horaInicio: "09:00",
      horaFin: horaFinInicial(canal.duracionMinutos),
    },
  ]);

  // Estudiante
  const [lugar, setLugar] = useState("");

  // Cliente / Paciente
  const [pacientes, setPacientes] = useState<PacienteResponse[] | null>(null);
  const [pacienteId, setPacienteId] = useState(0);
  const [acepta, setAcepta] = useState(false);
  const [formPaciente, setFormPaciente] = useState(false);

  // Envío y errores
  const [intentoEnviar, setIntentoEnviar] = useState(false);
  const [enviando, setEnviando] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (lado !== "Paciente" || pacientes !== null) return;
    let cancelado = false;
    listarMisPacientes()
      .then((data) => {
        if (!cancelado) setPacientes(data);
      })
      .catch(() => {
        // No bloquea: el cliente puede dar de alta un paciente nuevo desde acá.
        if (!cancelado) setPacientes([]);
      });
    return () => {
      cancelado = true;
    };
  }, [lado, pacientes]);

  const compatibles = (pacientes ?? []).filter((p) => p.tipo === canal.tipoPaciente);
  const tipoTexto = canal.tipoPaciente === "Animal" ? "mascota" : "persona";

  function actualizarFranja(uid: number, patch: Partial<Omit<FranjaDraft, "uid">>) {
    setFranjas((prev) => prev.map((f) => (f.uid === uid ? { ...f, ...patch } : f)));
  }

  function agregarFranja() {
    if (franjas.length >= MAX_FRANJAS) return;
    const usados = new Set(franjas.map((f) => f.diaSemana));
    const siguienteDia = DIAS_SEMANA.find((d) => !usados.has(d.valor))?.valor ?? "Lunes";
    const uid = nextUid.current++;
    setFranjas((prev) => [
      ...prev,
      {
        uid,
        diaSemana: siguienteDia,
        horaInicio: "09:00",
        horaFin: horaFinInicial(canal.duracionMinutos),
      },
    ]);
  }

  function quitarFranja(uid: number) {
    if (franjas.length <= 1) return;
    setFranjas((prev) => prev.filter((f) => f.uid !== uid));
  }

  function onPacienteCreado(nuevo: PacienteResponse) {
    setPacientes((prev) => [nuevo, ...(prev ?? [])]);
    if (nuevo.tipo === canal.tipoPaciente) {
      setPacienteId(nuevo.id);
    }
    setFormPaciente(false);
  }

  const errorLugar =
    intentoEnviar && lado === "Estudiante" && !lugar.trim()
      ? "Indicá el lugar donde vas a atender."
      : null;

  const errorPaciente =
    intentoEnviar && lado === "Paciente" && pacienteId <= 0
      ? `Elegí ${canal.tipoPaciente === "Animal" ? "una mascota" : "una persona"} para anotar.`
      : null;

  const errorRequisitos =
    intentoEnviar && lado === "Paciente" && !acepta
      ? "Tenés que aceptar los requisitos previos del canal."
      : null;

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    setIntentoEnviar(true);
    setError(null);

    const hayFranjaInvalida = franjas.some((f) => errorDeFranja(f, canal.duracionMinutos) !== null);
    if (
      franjas.length === 0 ||
      franjas.length > MAX_FRANJAS ||
      hayFranjaInvalida ||
      (lado === "Estudiante" && !lugar.trim()) ||
      (lado === "Paciente" && (pacienteId <= 0 || !acepta))
    ) {
      setError("Revisá los datos marcados antes de anotarte.");
      return;
    }

    const franjasReq = franjas.map((f) => ({
      diaSemana: f.diaSemana,
      horaInicio: aHoraBackend(f.horaInicio),
      horaFin: aHoraBackend(f.horaFin),
    }));

    setEnviando(true);
    try {
      const entrada =
        lado === "Estudiante"
          ? await anotarseComoEstudiante(canal.id, {
              lugar: lugar.trim(),
              franjas: franjasReq,
            })
          : await anotarseComoPaciente(canal.id, {
              pacienteId,
              requisitosAceptados: true,
              franjas: franjasReq,
            });
      onExito(entrada);
    } catch (err) {
      setError(
        err instanceof ApiError
          ? err.message
          : "No pudimos completar tu anotación. Probá de nuevo.",
      );
      setEnviando(false);
    }
  }

  return (
    <>
      <HojaFormulario
        titulo={`Anotarme en ${canal.nombre}`}
        descripcion={`${canal.materiaNombre} · ${canal.duracionMinutos} min · Sin costo`}
        onCerrar={onCerrar}
        onSubmit={handleSubmit}
        enviando={enviando}
        enviar="Anotarme en la cola"
        error={error}
        errorTitulo={esErrorSuspension(error) ? "Tenés una suspensión vigente en este canal." : undefined}
      >
        <div className="grid gap-5">
          {puedeEstudiante && puedeCliente && (
            <fieldset className="grid gap-2">
              <legend className="text-[15px] font-semibold text-ink">¿Cómo te anotás?</legend>
              <div
                role="radiogroup"
                aria-label="Rol para anotarse"
                className="grid grid-cols-2 gap-1 rounded-control bg-surface-2 p-1"
              >
                <button
                  type="button"
                  role="radio"
                  aria-checked={lado === "Estudiante"}
                  onClick={() => {
                    setLado("Estudiante");
                    setError(null);
                  }}
                  className={`flex min-h-11 items-center justify-center gap-2 rounded-button px-3 py-2 text-[15px] font-semibold transition-colors ${
                    lado === "Estudiante"
                      ? "bg-surface text-ink shadow-thumb dark:bg-surface-3"
                      : "text-ink-2 hover:text-ink"
                  }`}
                >
                  <Icono nombre="cap" className="size-4.5" />
                  <span>Estudiante</span>
                </button>
                <button
                  type="button"
                  role="radio"
                  aria-checked={lado === "Paciente"}
                  onClick={() => {
                    setLado("Paciente");
                    setError(null);
                  }}
                  className={`flex min-h-11 items-center justify-center gap-2 rounded-button px-3 py-2 text-[15px] font-semibold transition-colors ${
                    lado === "Paciente"
                      ? "bg-surface text-ink shadow-thumb dark:bg-surface-3"
                      : "text-ink-2 hover:text-ink"
                  }`}
                >
                  <Icono nombre={canal.tipoPaciente === "Animal" ? "paw" : "user"} className="size-4.5" />
                  <span>Paciente</span>
                </button>
              </div>
            </fieldset>
          )}

          {lado === "Estudiante" ? (
            <Field
              label="Lugar de atención"
              htmlFor="anotarse-lugar"
              ayuda="Cátedra, clínica o consultorio donde vas a atender."
              error={errorLugar}
            >
              <Input
                id="anotarse-lugar"
                maxLength={200}
                value={lugar}
                onChange={(e) => setLugar(e.target.value)}
                placeholder="Ej: Clínica de la FOUNNE, Av. Libertad 5450, box 12"
                aria-invalid={errorLugar ? true : undefined}
                aria-describedby={errorLugar ? "anotarse-lugar-error" : "anotarse-lugar-ayuda"}
              />
            </Field>
          ) : (
            <div className="grid gap-5">
              <div className="grid gap-2.5">
                {pacientes === null ? (
                  <Esqueleto className="h-12 w-full rounded-control" />
                ) : compatibles.length > 0 ? (
                  <Field
                    label={`Paciente (${tipoTexto})`}
                    htmlFor="anotarse-paciente"
                    error={errorPaciente}
                  >
                    <Select
                      id="anotarse-paciente"
                      value={pacienteId}
                      onChange={(e) => setPacienteId(Number(e.target.value))}
                      aria-invalid={errorPaciente ? true : undefined}
                      aria-describedby={errorPaciente ? "anotarse-paciente-error" : undefined}
                    >
                      <option value={0}>Elegí un paciente</option>
                      {compatibles.map((pa) => (
                        <option key={pa.id} value={pa.id}>
                          {pa.nombreCompleto}
                          {pa.especie ? ` (${pa.especie.toLowerCase()})` : ""}
                        </option>
                      ))}
                    </Select>
                  </Field>
                ) : (
                  <div className="grid gap-1">
                    <p className="text-[15px] text-ink-2">
                      Este canal es para {canal.tipoPaciente === "Animal" ? "una mascota" : "una persona"} y todavía no
                      cargaste ninguna.
                    </p>
                    {errorPaciente && (
                      <p className="flex items-start gap-1.5 text-[14px] font-medium text-danger">
                        <Icono nombre="alert-circle" className="size-[18px]" />
                        {errorPaciente}
                      </p>
                    )}
                  </div>
                )}

                <Boton
                  variante="secundario"
                  tamano="sm"
                  onClick={() => setFormPaciente(true)}
                  className="justify-self-start"
                >
                  <Icono nombre="plus" />
                  {canal.tipoPaciente === "Animal" ? "Agregar una mascota" : "Agregar una persona"}
                </Boton>
              </div>

              <div>
                <p className="text-[15px] font-semibold text-ink">Requisitos previos</p>
                <p className="mt-1.5 rounded-notice bg-surface-2 px-3.5 py-3 text-[15px] whitespace-pre-line text-ink">
                  {canal.requisitosPrevios ?? "Este canal no tiene requisitos previos especiales."}
                </p>
                <label className="mt-2 flex min-h-11 cursor-pointer items-start gap-3 py-2 text-[15px] leading-[1.45]">
                  <input
                    type="checkbox"
                    className="mt-0.5 size-5 shrink-0 accent-accent"
                    checked={acepta}
                    onChange={(e) => setAcepta(e.target.checked)}
                    aria-invalid={errorRequisitos ? true : undefined}
                    aria-describedby={errorRequisitos ? "anotarse-req-error" : undefined}
                  />
                  <span>
                    Leí los requisitos y el paciente los cumple. Me comprometo a responder si llega una propuesta y a
                    asistir el día del turno.
                  </span>
                </label>
                {errorRequisitos && (
                  <p id="anotarse-req-error" className="flex items-start gap-1.5 text-[14px] font-medium text-danger">
                    <Icono nombre="alert-circle" className="size-[18px]" />
                    {errorRequisitos}
                  </p>
                )}
              </div>
            </div>
          )}

          <EditorFranjas
            franjas={franjas}
            duracionMinutos={canal.duracionMinutos}
            intentoEnviar={intentoEnviar}
            onActualizar={actualizarFranja}
            onAgregar={agregarFranja}
            onQuitar={quitarFranja}
          />
        </div>
      </HojaFormulario>

      {formPaciente && (
        <PacienteForm onCerrar={() => setFormPaciente(false)} onExito={onPacienteCreado} />
      )}
    </>
  );
}
