"use client";

// Alta y edición de un canal del Banco de Turnos (solo Admin), en la Hoja del
// sistema. Sin `canal`, da de alta; con `canal`, edita (la materia queda
// bloqueada: las entradas ya anotadas quedaron ligadas a ella).

import { useEffect, useState, type FormEvent } from "react";
import {
  actualizarCanal,
  crearCanal,
  type CanalResponse,
  type GuardarCanalInput,
} from "@/lib/canalesAdmin";
import { listarMaterias, type Materia } from "@/lib/practicas";
import type { TipoPaciente } from "@/lib/pacientes";
import { ApiError } from "@/lib/api";
import { Aviso } from "@/components/ds/Aviso";
import { Cargando, Esqueleto } from "@/components/ds/Estados";
import { Field, Input, Select, Textarea } from "@/components/ui";
import { HojaFormulario } from "@/components/panel/HojaFormulario";

export function CanalForm({
  canal,
  onCerrar,
  onGuardado,
}: {
  canal?: CanalResponse;
  onCerrar: () => void;
  onGuardado: (canal: CanalResponse) => void;
}) {
  const [materias, setMaterias] = useState<Materia[] | null>(null);
  const [cargaError, setCargaError] = useState<string | null>(null);

  const [materiaId, setMateriaId] = useState(canal?.materiaId ?? 0);
  const [nombre, setNombre] = useState(canal?.nombre ?? "");
  const [tipoPaciente, setTipoPaciente] = useState<TipoPaciente>(canal?.tipoPaciente ?? "Humano");
  const [duracionMinutos, setDuracionMinutos] = useState(canal?.duracionMinutos ?? 60);
  const [requisitos, setRequisitos] = useState(canal?.requisitosPrevios ?? "");

  const [error, setError] = useState<string | null>(null);
  const [enviando, setEnviando] = useState(false);

  useEffect(() => {
    if (canal) return; // editando: la materia va bloqueada, no hace falta la lista completa
    let cancelado = false;
    listarMaterias()
      .then((data) => {
        if (!cancelado) setMaterias(data.filter((m) => m.activa));
      })
      .catch((err) => {
        if (!cancelado)
          setCargaError(err instanceof ApiError ? err.message : "No hay conexión con LEX. Cerrá y probá de nuevo.");
      });
    return () => {
      cancelado = true;
    };
  }, [canal]);

  async function handleSubmit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    if (!canal && !materiaId) return setError("Elegí la materia.");
    if (!nombre.trim()) return setError("Ponele un nombre al canal.");

    setEnviando(true);
    try {
      const datos: GuardarCanalInput = {
        nombre: nombre.trim(),
        tipoPaciente,
        duracionMinutos,
        requisitosPrevios: requisitos.trim() || undefined,
      };
      const resultado = canal
        ? await actualizarCanal(canal.id, datos)
        : await crearCanal({ ...datos, materiaId });
      onGuardado(resultado);
    } catch (err) {
      setError(
        err instanceof ApiError
          ? err.message
          : `No pudimos ${canal ? "guardar los cambios" : "crear el canal"}. Probá de nuevo.`,
      );
      setEnviando(false);
    }
  }

  const titulo = canal ? `Editar ${canal.nombre}` : "Nuevo canal";
  const descripcion = canal
    ? "Los cambios no afectan las entradas ni los emparejamientos ya creados."
    : "Un canal junta dos colas, estudiante y paciente, para una materia.";

  if (!canal && cargaError)
    return (
      <HojaFormulario titulo={titulo} descripcion={descripcion} onCerrar={onCerrar}>
        <Aviso tono="danger" titulo="No pudimos cargar las materias.">
          {cargaError}
        </Aviso>
      </HojaFormulario>
    );

  if (!canal && materias === null)
    return (
      <HojaFormulario titulo={titulo} descripcion={descripcion} onCerrar={onCerrar}>
        <Cargando etiqueta="Cargando materias">
          <div className="grid gap-5">
            {[0, 1].map((i) => (
              <div key={i} className="grid gap-1.5">
                <Esqueleto className="h-4 w-24" />
                <Esqueleto className="h-12 rounded-control" />
              </div>
            ))}
          </div>
        </Cargando>
      </HojaFormulario>
    );

  if (!canal && materias?.length === 0)
    return (
      <HojaFormulario titulo={titulo} descripcion={descripcion} onCerrar={onCerrar}>
        <Aviso tono="warn" titulo="No hay materias activas.">
          Para crear un canal hace falta al menos una materia activa en el seed.
        </Aviso>
      </HojaFormulario>
    );

  return (
    <HojaFormulario
      titulo={titulo}
      descripcion={descripcion}
      onCerrar={onCerrar}
      onSubmit={handleSubmit}
      enviando={enviando}
      error={error}
      enviar={canal ? "Guardar cambios" : "Crear canal"}
    >
      <div className="grid gap-5">
        {canal ? (
          <Field
            label="Materia"
            htmlFor="materia"
            ayuda="No se puede cambiar: las entradas ya anotadas en este canal quedaron ligadas a esta materia."
          >
            <Input id="materia" value={`${canal.materiaNombre} · ${canal.carreraNombre}`} disabled readOnly />
          </Field>
        ) : (
          <Field label="Materia" htmlFor="materia">
            <Select id="materia" value={materiaId} onChange={(e) => setMateriaId(Number(e.target.value))}>
              <option value={0}>Elegí una materia…</option>
              {(materias ?? []).map((m) => (
                <option key={m.id} value={m.id}>
                  {m.nombre} · {m.carreraNombre}
                </option>
              ))}
            </Select>
          </Field>
        )}

        <Field
          label="Nombre del canal"
          htmlFor="nombre"
          ayuda="Lo que va a ver quien se anota: el tipo de práctica que ofrece este canal."
        >
          <Input
            id="nombre"
            value={nombre}
            maxLength={200}
            placeholder="Ej: Operatoria dental — caries simples"
            onChange={(e) => setNombre(e.target.value)}
          />
        </Field>

        <div className="grid grid-cols-2 items-end gap-3">
          <Field label="Paciente" htmlFor="tipo">
            <Select id="tipo" value={tipoPaciente} onChange={(e) => setTipoPaciente(e.target.value as TipoPaciente)}>
              <option value="Humano">Una persona</option>
              <option value="Animal">Una mascota</option>
            </Select>
          </Field>
          <Field label="Duración (minutos)" htmlFor="duracion">
            <Input
              id="duracion"
              type="number"
              min={15}
              max={480}
              step={5}
              value={duracionMinutos}
              onChange={(e) => setDuracionMinutos(Number(e.target.value))}
            />
          </Field>
        </div>

        <Field
          label="Requisitos previos (opcional)"
          htmlFor="requisitos"
          ayuda="Lo que tiene que traer o cumplir el paciente para anotarse."
        >
          <Textarea
            id="requisitos"
            rows={3}
            maxLength={2000}
            value={requisitos}
            placeholder="Ej: traer radiografía periapical o panorámica de menos de 6 meses."
            onChange={(e) => setRequisitos(e.target.value)}
          />
        </Field>
      </div>
    </HojaFormulario>
  );
}
