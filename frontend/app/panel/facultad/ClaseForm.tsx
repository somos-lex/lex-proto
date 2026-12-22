"use client";
// Alta y edición de una clase de diagnóstico (Admin y AdminFacultad), en la Hoja del
// sistema. Sin `clase`, publica; con `clase`, edita (la página solo la abre si
// puedeEditarClase). Todas las horas son de Argentina (UTC-3 fijo): fecha y hora van en
// dos inputs y se convierten con localARaUtcIso, nunca con el huso del navegador.

import { useEffect, useState, type FormEvent } from "react";
import { listarCarreras, type CarreraResponse } from "@/lib/catalogo";
import {
  editarDiagnostico,
  lugaresOcupados,
  mensajeDeFacultad,
  publicarDiagnostico,
  type DiagnosticoResponse,
  type GuardarDiagnosticoInput,
} from "@/lib/diagnosticos";
import { fechaARDe, formatHoraAR, localARaUtcIso } from "@/lib/practicas";
import { Aviso } from "@/components/ds/Aviso";
import { Cargando, Esqueleto } from "@/components/ds/Estados";
import { Field, Input, Select, Textarea } from "@/components/ui";
import { HojaFormulario } from "@/components/panel/HojaFormulario";

const fechaDe = (iso?: string) => (iso ? fechaARDe(Date.parse(iso)) : "");
const horaDe = (iso?: string) => (iso ? formatHoraAR(iso) : "");

type Errores = Partial<
  Record<"carrera" | "titulo" | "fecha" | "hora" | "duracion" | "lugar" | "cupo" | "desde" | "hasta", string>
>;

export function ClaseForm({
  clase,
  onCerrar,
  onGuardada,
}: {
  clase?: DiagnosticoResponse;
  onCerrar: () => void;
  onGuardada: (clase: DiagnosticoResponse) => void;
}) {
  const [carreras, setCarreras] = useState<CarreraResponse[] | null>(null);
  const [cargaError, setCargaError] = useState<string | null>(null);

  const [carreraId, setCarreraId] = useState(clase?.carreraId ?? 0);
  const [titulo, setTitulo] = useState(clase?.titulo ?? "");
  const [fecha, setFecha] = useState(fechaDe(clase?.fechaHoraInicio));
  const [hora, setHora] = useState(horaDe(clase?.fechaHoraInicio));
  const [duracion, setDuracion] = useState(String(clase?.duracionMinutos ?? 120));
  const [lugar, setLugar] = useState(clase?.lugar ?? "");
  const [indicaciones, setIndicaciones] = useState(clase?.indicaciones ?? "");
  const [cupo, setCupo] = useState(clase ? String(clase.cupo) : "");
  const [desdeFecha, setDesdeFecha] = useState(fechaDe(clase?.inscripcionDesde));
  const [desdeHora, setDesdeHora] = useState(horaDe(clase?.inscripcionDesde));
  const [hastaFecha, setHastaFecha] = useState(fechaDe(clase?.inscripcionHasta));
  const [hastaHora, setHastaHora] = useState(horaDe(clase?.inscripcionHasta));

  const [errores, setErrores] = useState<Errores>({});
  const [error, setError] = useState<string | null>(null);
  const [enviando, setEnviando] = useState(false);

  useEffect(() => {
    let cancelado = false;
    listarCarreras()
      .then((data) => {
        if (!cancelado) setCarreras(data);
      })
      .catch((err) => {
        if (!cancelado) setCargaError(mensajeDeFacultad(err, "No hay conexión con LEX. Cerrá y probá de nuevo."));
      });
    return () => {
      cancelado = true;
    };
  }, []);

  const ocupados = clase ? lugaresOcupados(clase) : 0;
  const tieneInscriptos = clase ? lugaresOcupados(clase) + clase.enEspera > 0 : false;
  const carreraBloqueada = Boolean(clase) && tieneInscriptos;

  /** Lo mismo que valida el backend (ODO-02); los demás errores los devuelve él. */
  function validar(): { errores: Errores; input?: GuardarDiagnosticoInput } {
    const e: Errores = {};
    if (!carreraId) e.carrera = "Elegí la carrera.";
    if (!titulo.trim()) e.titulo = "Poné un título para la clase.";
    if (!fecha) e.fecha = "Elegí el día de la clase.";
    if (!hora) e.hora = "Elegí la hora de inicio.";
    const dur = Number(duracion);
    if (!Number.isInteger(dur) || dur < 1) e.duracion = "La duración tiene que ser mayor a cero.";
    if (!lugar.trim()) e.lugar = "Decí dónde es la clase.";

    const cupoNum = Number(cupo);
    if (!Number.isInteger(cupoNum) || cupoNum < 1) e.cupo = "El cupo tiene que ser mayor a cero.";
    else if (cupoNum < ocupados)
      e.cupo = `No podés bajar el cupo a menos de ${ocupados}, que son los lugares ocupados.`;

    if (!desdeFecha || !desdeHora) e.desde = "Elegí cuándo se abre la inscripción.";
    if (!hastaFecha || !hastaHora) e.hasta = "Elegí cuándo se cierra la inscripción.";

    if (!e.fecha && !e.hora && !e.desde && !e.hasta) {
      const inicio = Date.parse(localARaUtcIso(fecha, hora));
      const desde = Date.parse(localARaUtcIso(desdeFecha, desdeHora));
      const hasta = Date.parse(localARaUtcIso(hastaFecha, hastaHora));
      if (desde >= hasta) e.hasta = "La inscripción tiene que cerrar después de abrir.";
      else if (hasta >= inicio) e.hasta = "La inscripción tiene que cerrar antes de que empiece la clase.";
    }

    if (Object.keys(e).length > 0) return { errores: e };
    return {
      errores: e,
      input: {
        carreraId,
        titulo: titulo.trim(),
        fechaHoraInicio: localARaUtcIso(fecha, hora),
        duracionMinutos: dur,
        lugar: lugar.trim(),
        indicaciones: indicaciones.trim() || undefined,
        cupo: cupoNum,
        inscripcionDesde: localARaUtcIso(desdeFecha, desdeHora),
        inscripcionHasta: localARaUtcIso(hastaFecha, hastaHora),
      },
    };
  }

  async function handleSubmit(ev: FormEvent) {
    ev.preventDefault();
    setError(null);
    const resultado = validar();
    setErrores(resultado.errores);
    if (!resultado.input) {
      setError("Revisá los campos marcados.");
      return;
    }
    setEnviando(true);
    try {
      const guardada = clase
        ? await editarDiagnostico(clase.id, resultado.input)
        : await publicarDiagnostico(resultado.input);
      onGuardada(guardada);
    } catch (err) {
      setError(
        mensajeDeFacultad(
          err,
          clase ? "No pudimos guardar los cambios. Probá de nuevo." : "No pudimos publicar la clase. Probá de nuevo.",
        ),
      );
      setEnviando(false);
    }
  }

  const tituloHoja = clase ? "Editar la clase" : "Publicar clase";
  const descripcion = clase
    ? "Podés cambiarla hasta que empiece. Todas las horas son de Argentina."
    : "Los pacientes se anotan mientras la inscripción está abierta. Todas las horas son de Argentina.";

  if (cargaError)
    return (
      <HojaFormulario titulo={tituloHoja} descripcion={descripcion} onCerrar={onCerrar}>
        <Aviso tono="danger" titulo="No pudimos cargar las carreras.">
          {cargaError}
        </Aviso>
      </HojaFormulario>
    );

  if (carreras === null)
    return (
      <HojaFormulario titulo={tituloHoja} descripcion={descripcion} onCerrar={onCerrar}>
        <Cargando etiqueta="Cargando carreras">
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

  if (carreras.length === 0)
    return (
      <HojaFormulario titulo={tituloHoja} descripcion={descripcion} onCerrar={onCerrar}>
        <Aviso tono="warn" titulo="No hay carreras cargadas.">
          Para publicar una clase hace falta al menos una carrera en el catálogo.
        </Aviso>
      </HojaFormulario>
    );

  // Atributos de accesibilidad de un control con error de cliente.
  const a11y = (campo: keyof Errores, id: string) => ({
    "aria-invalid": errores[campo] ? (true as const) : undefined,
    "aria-describedby": errores[campo] ? `${id}-error` : undefined,
  });

  return (
    <HojaFormulario
      titulo={tituloHoja}
      descripcion={descripcion}
      onCerrar={onCerrar}
      onSubmit={handleSubmit}
      enviando={enviando}
      error={error}
      enviar={clase ? "Guardar cambios" : "Publicar clase"}
    >
      <div className="grid gap-5">
        <Field
          label="Carrera"
          htmlFor="carrera"
          error={errores.carrera}
          ayuda={clase ? "Si la clase ya tiene inscriptos, no se puede cambiar la carrera." : undefined}
        >
          <Select
            id="carrera"
            value={carreraId}
            disabled={carreraBloqueada}
            onChange={(e) => setCarreraId(Number(e.target.value))}
            {...a11y("carrera", "carrera")}
          >
            <option value={0}>Elegí una carrera…</option>
            {carreras.map((c) => (
              <option key={c.carreraId} value={c.carreraId}>
                {c.nombre}
              </option>
            ))}
          </Select>
        </Field>

        <Field label="Título" htmlFor="titulo" error={errores.titulo}>
          <Input
            id="titulo"
            value={titulo}
            placeholder="Ej: Clase de diagnóstico"
            onChange={(e) => setTitulo(e.target.value)}
            {...a11y("titulo", "titulo")}
          />
        </Field>

        <div className="grid grid-cols-2 items-start gap-3">
          <Field label="Fecha de la clase" htmlFor="fecha" error={errores.fecha}>
            <Input id="fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} {...a11y("fecha", "fecha")} />
          </Field>
          <Field label="Hora de inicio" htmlFor="hora" error={errores.hora}>
            <Input id="hora" type="time" value={hora} onChange={(e) => setHora(e.target.value)} {...a11y("hora", "hora")} />
          </Field>
        </div>

        <div className="grid grid-cols-2 items-start gap-3">
          <Field label="Duración (minutos)" htmlFor="duracion" error={errores.duracion}>
            <Input
              id="duracion"
              type="number"
              min={5}
              step={5}
              inputMode="numeric"
              value={duracion}
              onChange={(e) => setDuracion(e.target.value)}
              {...a11y("duracion", "duracion")}
            />
          </Field>
          <Field
            label="Cupo"
            htmlFor="cupo"
            error={errores.cupo}
            ayuda={clase ? `Hay ${ocupados} lugares ocupados; no podés bajar el cupo por debajo de ese número.` : undefined}
          >
            <Input
              id="cupo"
              type="number"
              min={clase ? Math.max(1, ocupados) : 1}
              inputMode="numeric"
              value={cupo}
              onChange={(e) => setCupo(e.target.value)}
              {...a11y("cupo", "cupo")}
            />
          </Field>
        </div>

        <Field label="Lugar" htmlFor="lugar" error={errores.lugar}>
          <Input
            id="lugar"
            value={lugar}
            placeholder="Ej: Facultad de Odontología, Planta baja"
            onChange={(e) => setLugar(e.target.value)}
            {...a11y("lugar", "lugar")}
          />
        </Field>

        <Field
          label="Indicaciones (opcional)"
          htmlFor="indicaciones"
          ayuda="Lo que tiene que traer o saber el paciente antes de venir."
        >
          <Textarea
            id="indicaciones"
            rows={3}
            value={indicaciones}
            placeholder="Ej: Traé tu DNI y estudios previos, si los tenés."
            onChange={(e) => setIndicaciones(e.target.value)}
          />
        </Field>

        <fieldset className="grid gap-5">
          <legend className="mb-3 text-[15px] font-medium text-ink">Inscripción</legend>
          <p className="-mt-2 text-[14px] text-ink-2">Desde y hasta cuándo se pueden anotar. Tiene que cerrar antes de que empiece la clase.</p>
          <div className="grid grid-cols-2 items-start gap-3">
            <Field label="Inscripción desde (fecha)" htmlFor="desde-fecha" error={errores.desde}>
              <Input id="desde-fecha" type="date" value={desdeFecha} onChange={(e) => setDesdeFecha(e.target.value)} {...a11y("desde", "desde-fecha")} />
            </Field>
            <Field label="Inscripción desde (hora)" htmlFor="desde-hora">
              <Input id="desde-hora" type="time" value={desdeHora} onChange={(e) => setDesdeHora(e.target.value)} />
            </Field>
          </div>
          <div className="grid grid-cols-2 items-start gap-3">
            <Field label="Inscripción hasta (fecha)" htmlFor="hasta-fecha" error={errores.hasta}>
              <Input id="hasta-fecha" type="date" value={hastaFecha} onChange={(e) => setHastaFecha(e.target.value)} {...a11y("hasta", "hasta-fecha")} />
            </Field>
            <Field label="Inscripción hasta (hora)" htmlFor="hasta-hora">
              <Input id="hasta-hora" type="time" value={hastaHora} onChange={(e) => setHastaHora(e.target.value)} />
            </Field>
          </div>
        </fieldset>
      </div>
    </HojaFormulario>
  );
}
