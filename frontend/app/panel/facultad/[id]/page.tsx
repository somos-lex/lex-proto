"use client";

// Inscriptos de una clase de diagnóstico (Admin y AdminFacultad): quién se anotó, en qué estado está
// cada persona y, desde la hora de inicio, quién asistió. Muestra datos de personas (DNI y teléfono):
// solo se llega desde el panel y detrás de RequireRole; ninguna pantalla pública la enlaza.

import { use, useEffect, useState } from "react";
import Link from "next/link";
import { RequireRole } from "@/components/RequireRole";
import { Boton } from "@/components/Boton";
import { Chip, type TonoChip } from "@/components/ds/Chip";
import { Aviso } from "@/components/ds/Aviso";
import { Cargando, Esqueleto, Vacio } from "@/components/ds/Estados";
import { Toast } from "@/components/ds/Toast";
import { Icono, type NombreIcono } from "@/components/Icono";
import { EncabezadoPagina, Pagina } from "@/components/trabajo/Pagina";
import {
  listarDiagnosticosFacultad,
  listarInscriptos,
  lugaresOcupados,
  marcarAsistencia,
  mensajeDeFacultad,
  yaEmpezo,
  type DiagnosticoResponse,
  type EstadoInscripcionDiagnostico,
  type InscriptoClase,
} from "@/lib/diagnosticos";
import { formatFechaAR, formatFechaHoraAR } from "@/lib/practicas";
import { useAhora } from "@/lib/useAhora";

const ESTADOS: Record<EstadoInscripcionDiagnostico, { etiqueta: string; tono: TonoChip; icono: NombreIcono }> = {
  Inscripta: { etiqueta: "Inscripta", tono: "neutro", icono: "clock" },
  EnEspera: { etiqueta: "En espera", tono: "warn", icono: "clock" },
  Confirmada: { etiqueta: "Confirmada", tono: "ok", icono: "check-circle" },
  Asistio: { etiqueta: "Asistió", tono: "ok", icono: "check" },
  Ausente: { etiqueta: "Ausente", tono: "warn", icono: "x" },
  Cancelada: { etiqueta: "Cancelada", tono: "neutro", icono: "x" },
};

// A quién se le puede marcar la asistencia (y corregirla): a quien confirmó.
const MARCABLES: EstadoInscripcionDiagnostico[] = ["Confirmada", "Asistio", "Ausente"];

export default function InscriptosClasePage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  return (
    <RequireRole roles={["Admin", "AdminFacultad"]}>
      <DetalleClase claseId={Number(id)} />
    </RequireRole>
  );
}

function DetalleClase({ claseId }: { claseId: number }) {
  // Sin hora real (SSR/hidratación) no se habilita nada que dependa del tiempo.
  const ahora = useAhora();
  const idValido = Number.isInteger(claseId) && claseId > 0;

  const [clase, setClase] = useState<DiagnosticoResponse | null>(null);
  const [inscriptos, setInscriptos] = useState<InscriptoClase[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);

  const [enviando, setEnviando] = useState<number | null>(null);
  const [errorAsistencia, setErrorAsistencia] = useState<string | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  useEffect(() => {
    if (!idValido) return;
    let cancelado = false;
    // La clase se busca en el listado de la facultad: trae todas, también las realizadas y canceladas.
    Promise.all([listarDiagnosticosFacultad(), listarInscriptos(claseId)])
      .then(([clases, lista]) => {
        if (cancelado) return;
        const encontrada = clases.find((c) => c.id === claseId);
        if (!encontrada) {
          setError("No encontramos esa clase. Volvé a la lista y elegila de nuevo.");
          return;
        }
        setClase(encontrada);
        setInscriptos(lista);
        setError(null);
      })
      .catch((err) => {
        if (!cancelado) setError(mensajeDeFacultad(err, "No pudimos cargar los inscriptos."));
      });
    return () => {
      cancelado = true;
    };
  }, [claseId, idValido, version]);

  function reintentar() {
    setClase(null);
    setInscriptos(null);
    setError(null);
    setVersion((v) => v + 1);
  }

  async function marcar(inscripto: InscriptoClase, asistio: boolean) {
    setEnviando(inscripto.id);
    setErrorAsistencia(null);
    try {
      await marcarAsistencia(inscripto.id, asistio);
      const estado: EstadoInscripcionDiagnostico = asistio ? "Asistio" : "Ausente";
      setInscriptos((lista) => lista?.map((i) => (i.id === inscripto.id ? { ...i, estado } : i)) ?? lista);
      setToast(`${inscripto.pacienteNombre}: ${asistio ? "asistió" : "no asistió"}.`);
    } catch (err) {
      setErrorAsistencia(mensajeDeFacultad(err, "No pudimos guardar la asistencia. Probá de nuevo."));
    } finally {
      setEnviando(null);
    }
  }

  const marcable = clase !== null && ahora !== null && clase.estado !== "Cancelada" && yaEmpezo(clase, ahora);

  const volver = (
    <div className="mb-2">
      <Link
        href="/panel/facultad"
        className="inline-flex min-h-11 items-center gap-1.5 text-[15px] font-semibold text-ink-2 hover:text-ink"
      >
        <Icono nombre="chev-r" className="size-4 rotate-180" />
        <span>Volver a las clases</span>
      </Link>
    </div>
  );

  if (!idValido) {
    return (
      <Pagina>
        <EncabezadoPagina antes={volver} titulo="Inscriptos" />
        <div className="mt-8">
          <Vacio icono="calendar" titulo="No encontramos esa clase">
            El link no es válido. Volvé a la lista y elegí la clase de nuevo.
          </Vacio>
        </div>
      </Pagina>
    );
  }

  return (
    <Pagina>
      <EncabezadoPagina
        antes={volver}
        titulo={clase ? clase.titulo : "Inscriptos de la clase"}
        bajada={clase ? `${formatFechaHoraAR(clase.fechaHoraInicio)} · ${clase.lugar}` : undefined}
      />

      {clase && (
        <p className="mt-3 text-[15px] text-ink-2">
          {lugaresOcupados(clase)} de {clase.cupo} lugares ocupados ·{" "}
          {clase.enEspera > 0 ? `${clase.enEspera} en espera` : "sin lista de espera"}
        </p>
      )}

      {error && (
        <div className="mt-6">
          <Aviso
            tono="danger"
            titulo="No pudimos cargar los inscriptos"
            acciones={
              <Boton variante="secundario" tamano="sm" onClick={reintentar}>
                Reintentar
              </Boton>
            }
          >
            {error}
          </Aviso>
        </div>
      )}

      {clase?.estado === "Cancelada" && (
        <Aviso tono="neutro" titulo="Esta clase se canceló." className="mt-6">
          Todas las inscripciones quedaron canceladas y no se generó ninguna sanción.
        </Aviso>
      )}

      {clase && clase.estado !== "Cancelada" && ahora !== null && !marcable && (
        <Aviso tono="info" titulo="La asistencia se marca desde que empieza la clase." className="mt-6">
          Vas a poder hacerlo desde el {formatFechaHoraAR(clase.fechaHoraInicio)}.
        </Aviso>
      )}

      {errorAsistencia && (
        <Aviso tono="danger" titulo="No se pudo guardar la asistencia" className="mt-6">
          {errorAsistencia}
        </Aviso>
      )}

      <div className="mt-8">
        {inscriptos === null ? (
          error ? null : (
            <Cargando etiqueta="Cargando inscriptos">
              <div className="space-y-4">
                <EsqueletoInscripto />
                <EsqueletoInscripto />
                <EsqueletoInscripto />
              </div>
            </Cargando>
          )
        ) : inscriptos.length === 0 ? (
          <Vacio icono="users" titulo="Todavía no hay inscriptos">
            Cuando alguien se anote a esta clase, lo vas a ver acá.
          </Vacio>
        ) : (
          <>
            <TablaInscriptos inscriptos={inscriptos} marcable={marcable} enviando={enviando} onMarcar={marcar} />
            <ul className="space-y-4 md:hidden">
              {inscriptos.map((i) => (
                <TarjetaInscripto key={i.id} inscripto={i} marcable={marcable} enviando={enviando} onMarcar={marcar} />
              ))}
            </ul>
          </>
        )}
      </div>

      <Toast mensaje={toast} onCerrar={() => setToast(null)} conLateral />
    </Pagina>
  );
}

interface PropsAsistencia {
  marcable: boolean;
  enviando: number | null;
  onMarcar: (inscripto: InscriptoClase, asistio: boolean) => void;
}

/** DNI y teléfono pueden venir vacíos: una raya, nunca "null". */
function Dato({ valor }: { valor: string | null }) {
  if (!valor) {
    return (
      <>
        <span aria-hidden="true">—</span>
        <span className="sr-only">Sin dato</span>
      </>
    );
  }
  return <>{valor}</>;
}

function EstadoInscripto({ estado }: { estado: EstadoInscripcionDiagnostico }) {
  const e = ESTADOS[estado];
  return (
    <Chip tono={e.tono} icono={e.icono}>
      {e.etiqueta}
    </Chip>
  );
}

function Asistencia({ inscripto: i, marcable, enviando, onMarcar }: PropsAsistencia & { inscripto: InscriptoClase }) {
  if (!marcable || !MARCABLES.includes(i.estado)) return null;
  const asistio = i.estado === "Asistio";
  const ausente = i.estado === "Ausente";
  const ocupado = enviando !== null;
  return (
    <div role="group" aria-label={`Asistencia de ${i.pacienteNombre}`} className="flex flex-wrap gap-2">
      <Boton
        variante={asistio ? "tonal" : "secundario"}
        tamano="sm"
        aria-pressed={asistio}
        aria-label={`Marcar que ${i.pacienteNombre} asistió`}
        disabled={ocupado}
        onClick={() => !asistio && onMarcar(i, true)}
      >
        Asistió
      </Boton>
      <Boton
        variante={ausente ? "tonal" : "secundario"}
        tamano="sm"
        aria-pressed={ausente}
        aria-label={`Marcar que ${i.pacienteNombre} no asistió`}
        disabled={ocupado}
        onClick={() => !ausente && onMarcar(i, false)}
      >
        No asistió
      </Boton>
    </div>
  );
}

function TablaInscriptos({ inscriptos, ...asistencia }: { inscriptos: InscriptoClase[] } & PropsAsistencia) {
  return (
    <div className="hidden overflow-x-auto rounded-card bg-surface shadow-[0_0_0_1px_var(--color-line)] md:block dark:shadow-none">
      <table className="w-full text-left">
        <caption className="sr-only">Inscriptos de la clase</caption>
        <thead>
          <tr className="text-[14px] text-ink-2">
            <th scope="col" className="px-5 py-3 font-medium">Persona</th>
            <th scope="col" className="px-5 py-3 font-medium">DNI</th>
            <th scope="col" className="px-5 py-3 font-medium">Teléfono de contacto</th>
            <th scope="col" className="px-5 py-3 font-medium">Estado</th>
            {asistencia.marcable && (
              <th scope="col" className="px-5 py-3 font-medium">Asistencia</th>
            )}
          </tr>
        </thead>
        <tbody>
          {inscriptos.map((i) => (
            <tr key={i.id} className="border-t border-line align-top">
              <th scope="row" className="px-5 py-4 text-left text-[15px] font-medium text-ink">
                <span className="block">{i.pacienteNombre}</span>
                <span className="mt-0.5 block text-[14px] font-normal text-ink-2">
                  Se anotó el {formatFechaAR(i.fechaInscripcion)}
                </span>
              </th>
              <td className="px-5 py-4 text-[15px] text-ink">
                <Dato valor={i.pacienteDni} />
              </td>
              <td className="px-5 py-4 text-[15px] text-ink">
                <Dato valor={i.telefonoContacto} />
              </td>
              <td className="px-5 py-4">
                <EstadoInscripto estado={i.estado} />
              </td>
              {asistencia.marcable && (
                <td className="px-5 py-4">
                  <Asistencia inscripto={i} {...asistencia} />
                </td>
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function TarjetaInscripto({ inscripto: i, ...asistencia }: { inscripto: InscriptoClase } & PropsAsistencia) {
  return (
    <li className="grid gap-3 rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
      <div className="flex flex-wrap items-center gap-2">
        <h2 className="text-base font-semibold text-ink">{i.pacienteNombre}</h2>
        <EstadoInscripto estado={i.estado} />
      </div>
      <p className="-mt-2 text-[14px] text-ink-2">Se anotó el {formatFechaAR(i.fechaInscripcion)}</p>
      <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-[15px]">
        <dt className="text-ink-2">DNI</dt>
        <dd className="text-ink">
          <Dato valor={i.pacienteDni} />
        </dd>
        <dt className="text-ink-2">Teléfono de contacto</dt>
        <dd className="text-ink">
          <Dato valor={i.telefonoContacto} />
        </dd>
      </dl>
      <Asistencia inscripto={i} {...asistencia} />
    </li>
  );
}

function EsqueletoInscripto() {
  return (
    <div aria-hidden="true" className="rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none">
      <div className="space-y-2">
        <Esqueleto className="h-5 w-44" />
        <Esqueleto className="h-4 w-32" />
        <Esqueleto className="h-4 w-52" />
      </div>
    </div>
  );
}