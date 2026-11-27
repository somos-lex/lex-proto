"use client";

// Mis esperas (/panel/espera): propuestas activas, caídas recientes y colas
// donde la persona está esperando como Estudiante o Paciente (Cliente).
// Todo horario y antigüedad se muestra en hora de Argentina (UTC-3).

import { useState } from "react";
import Link from "next/link";
import { useAuth } from "@/contexts/AuthContext";
import { DIAS_SEMANA, type DiaSemana } from "@/lib/disponibilidad";
import {
  antiguedadDesde,
  cancelarEntrada,
  horaCorta,
  listarMisEntradas,
  renovarEntrada,
  teTocaEmparejamiento,
  type EmparejamientoResponse,
  type EntradaResponse,
  type EstadoEntradaCola,
} from "@/lib/colas";
import { formatFechaHoraCortaAR } from "@/lib/fechas";
import { formatFechaAR } from "@/lib/practicas";
import { usePendientes } from "@/lib/pendientes";
import { useAhora } from "@/lib/useAhora";
import { RequireRole } from "@/components/RequireRole";
import { Boton, clasesBoton } from "@/components/Boton";
import { Icono, type NombreIcono } from "@/components/Icono";
import { Aviso } from "@/components/ds/Aviso";
import { Chip, Contador, type TonoChip } from "@/components/ds/Chip";
import { Dialogo } from "@/components/ds/Dialogo";
import { Cargando, Esqueleto, Vacio } from "@/components/ds/Estados";
import { Toast } from "@/components/ds/Toast";
import { HojaEditarFranjas } from "@/components/panel/HojaEditarFranjas";
import { PropuestaCard, ordenarEmparejamientos } from "@/components/panel/PropuestaCard";
import { ErrorDeCarga } from "@/components/panel/Reintentar";
import { mensajeDeError, useCarga } from "@/components/panel/useCarga";
import { EncabezadoPagina, Pagina, TituloSeccion } from "@/components/trabajo/Pagina";

const ETIQUETA_DIA: Record<DiaSemana, string> = Object.fromEntries(
  DIAS_SEMANA.map((d) => [d.valor, d.etiqueta]),
) as Record<DiaSemana, string>;

const META_ENTRADA: Record<
  EstadoEntradaCola,
  { etiqueta: string; tono: TonoChip; icono: NombreIcono }
> = {
  Esperando: { etiqueta: "Esperando emparejamiento", tono: "info", icono: "clock" },
  EnPropuesta: { etiqueta: "Con propuesta activa", tono: "acento", icono: "clock" },
  Emparejada: { etiqueta: "Turno confirmado", tono: "ok", icono: "check-circle" },
  Cancelada: { etiqueta: "Cancelada", tono: "neutro", icono: "x" },
};

export default function MisEsperasPage() {
  return (
    <RequireRole roles={["Estudiante", "Cliente"]}>
      <MisEsperas />
    </RequireRole>
  );
}

function MisEsperas() {
  const { user } = useAuth();
  const uid = user?.usuarioId ?? null;
  const p = usePendientes();
  const ahora = useAhora();

  const entradas = useCarga(uid !== null ? `entradas-${uid}` : null, () => listarMisEntradas());
  const [cambiosEmp, setCambiosEmp] = useState<Record<number, EmparejamientoResponse>>({});
  const [cambiosEntrada, setCambiosEntrada] = useState<Record<number, EntradaResponse>>({});
  const [editandoFranjas, setEditandoFranjas] = useState<EntradaResponse | null>(null);
  const [renovandoId, setRenovandoId] = useState<number | null>(null);
  const [cancelando, setCancelando] = useState<EntradaResponse | null>(null);
  const [enviandoCancel, setEnviandoCancel] = useState(false);
  const [errorAccion, setErrorAccion] = useState<{ id: number; msg: string } | null>(null);
  const [toast, setToast] = useState<string | null>(null);

  const listaEntradas = (entradas.datos ?? []).map((e) => cambiosEntrada[e.id] ?? e);
  const activasEntrada = listaEntradas.filter(
    (e) => e.estado === "Esperando" || e.estado === "EnPropuesta",
  );
  const historialEntradas = listaEntradas.filter(
    (e) => e.estado === "Emparejada" || e.estado === "Cancelada",
  );

  const listaEmp = p.emparejamientos.map((e) => cambiosEmp[e.id] ?? e);
  const propActivas = ordenarEmparejamientos(
    listaEmp.filter((e) => e.estado === "PendienteAceptacion" || e.estado === "Confirmado"),
  );
  const propCaidas = listaEmp.filter((e) => e.estado === "Caido");
  const propRealizadas = listaEmp.filter((e) => e.estado === "Realizado");

  const porResponder = propActivas.filter(teTocaEmparejamiento).length;
  const cargandoTodo = entradas.cargando || p.cargando;
  const sinNada =
    !cargandoTodo &&
    !entradas.error &&
    !p.errorEmparejamientos &&
    propActivas.length === 0 &&
    propCaidas.length === 0 &&
    propRealizadas.length === 0 &&
    listaEntradas.length === 0;

  async function handleRenovar(e: EntradaResponse) {
    setRenovandoId(e.id);
    setErrorAccion(null);
    try {
      const actualizada = await renovarEntrada(e.id);
      setCambiosEntrada((prev) => ({ ...prev, [actualizada.id]: actualizada }));
      setToast(
        `Renovaste tu espera en ${e.canalNombre} hasta el ${formatFechaAR(actualizada.venceEn)}, conservando tu lugar.`,
      );
    } catch (err) {
      setErrorAccion({ id: e.id, msg: mensajeDeError(err) });
    } finally {
      setRenovandoId(null);
    }
  }

  async function handleConfirmarCancelar() {
    if (!cancelando) return;
    setEnviandoCancel(true);
    setErrorAccion(null);
    try {
      const cancelada = await cancelarEntrada(cancelando.id);
      setCambiosEntrada((prev) => ({ ...prev, [cancelada.id]: cancelada }));
      setToast(`Saliste de la cola de ${cancelando.canalNombre}.`);
      setCancelando(null);
      void p.recargar();
    } catch (err) {
      setErrorAccion({ id: cancelando.id, msg: mensajeDeError(err) });
      setCancelando(null);
    } finally {
      setEnviandoCancel(false);
    }
  }

  return (
    <Pagina>
      <EncabezadoPagina
        titulo="Mis esperas"
        bajada="Tus colas activas del Banco de Turnos y las propuestas de emparejamiento."
        acciones={
          <Link href="/practicas" className={clasesBoton({ variante: "secundario" })}>
            Explorar Banco de Turnos
          </Link>
        }
      />

      {cargandoTodo ? (
        <div className="mt-8">
          <Cargando etiqueta="Cargando tus esperas y propuestas">
            <div className="grid gap-4">
              <EsqueletoCard />
              <EsqueletoCard />
            </div>
          </Cargando>
        </div>
      ) : sinNada ? (
        <div className="mt-8">
          <Vacio
            icono="clock"
            titulo="Todavía no estás en ninguna cola"
            acciones={
              <Link href="/practicas" className={clasesBoton({ variante: "primario" })}>
                Explorar canales del Banco
              </Link>
            }
          >
            Anotate con tus franjas horarias en un canal de práctica para que el Banco de Turnos te avise apenas haya
            coincidencia.
          </Vacio>
        </div>
      ) : (
        <div className="mt-8 space-y-10">
          {p.errorEmparejamientos && (
            <ErrorDeCarga
              que="No pudimos cargar tus propuestas del Banco de Turnos."
              motivo="Revisá tu conexión y probá de nuevo."
              onReintentar={() => void p.recargar()}
            />
          )}

          {propActivas.length > 0 && (
            <section aria-labelledby="t-propuestas">
              <TituloSeccion
                id="t-propuestas"
                fin={
                  porResponder > 0 ? (
                    <Contador
                      n={porResponder}
                      etiqueta={`${porResponder} ${porResponder === 1 ? "propuesta por responder" : "propuestas por responder"}`}
                    />
                  ) : (
                    <span className="text-[15px] font-normal text-ink-3">({propActivas.length})</span>
                  )
                }
              >
                Propuestas y turnos por confirmar
              </TituloSeccion>
              <div className="grid gap-4">
                {propActivas.map((emp) => (
                  <PropuestaCard
                    key={emp.id}
                    emparejamiento={emp}
                    onActualizado={(msg, actualizado) => {
                      setCambiosEmp((prev) => ({ ...prev, [actualizado.id]: actualizado }));
                      setToast(msg);
                      void p.recargar();
                      entradas.recargar();
                    }}
                  />
                ))}
              </div>
            </section>
          )}

          {propCaidas.length > 0 && (
            <section aria-labelledby="t-caidas">
              <TituloSeccion
                id="t-caidas"
                fin={<span className="text-[15px] font-normal text-ink-3">({propCaidas.length})</span>}
              >
                Propuestas caídas
              </TituloSeccion>
              <div className="grid gap-4">
                {propCaidas.map((emp) => (
                  <PropuestaCard
                    key={emp.id}
                    emparejamiento={emp}
                    onActualizado={(msg, actualizado) => {
                      setCambiosEmp((prev) => ({ ...prev, [actualizado.id]: actualizado }));
                      setToast(msg);
                    }}
                  />
                ))}
              </div>
            </section>
          )}

          <section aria-labelledby="t-colas-activas">
            <TituloSeccion
              id="t-colas-activas"
              fin={
                activasEntrada.length > 0 ? (
                  <span className="text-[15px] font-normal text-ink-3">({activasEntrada.length})</span>
                ) : undefined
              }
            >
              Colas activas
            </TituloSeccion>

            {entradas.error ? (
              <ErrorDeCarga
                que="No pudimos cargar tus anotaciones en cola."
                motivo={entradas.error}
                onReintentar={entradas.reintentar}
              />
            ) : activasEntrada.length === 0 ? (
              <Vacio
                icono="clock"
                titulo="No tenés anotaciones activas en cola"
                acciones={
                  <Link href="/practicas" className={clasesBoton({ variante: "secundario", tamano: "sm" })}>
                    Anotarme en un canal
                  </Link>
                }
              >
                Si ya tenés una propuesta arriba o querés sumarte a otro canal, podés buscar uno desde el Banco de
                Turnos.
              </Vacio>
            ) : (
              <ul className="grid gap-4">
                {activasEntrada.map((ent) => (
                  <EntradaCard
                    key={ent.id}
                    entrada={ent}
                    ahora={ahora}
                    renovando={renovandoId === ent.id}
                    error={errorAccion?.id === ent.id ? errorAccion.msg : null}
                    onEditarFranjas={() => {
                      setErrorAccion(null);
                      setEditandoFranjas(ent);
                    }}
                    onRenovar={() => void handleRenovar(ent)}
                    onPedirCancelar={() => {
                      setErrorAccion(null);
                      setCancelando(ent);
                    }}
                  />
                ))}
              </ul>
            )}
          </section>

          {(historialEntradas.length > 0 || propRealizadas.length > 0) && (
            <section aria-labelledby="t-historial-espera">
              <TituloSeccion
                id="t-historial-espera"
                fin={
                  <span className="text-[15px] font-normal text-ink-3">
                    ({historialEntradas.length + propRealizadas.length})
                  </span>
                }
              >
                Historial
              </TituloSeccion>
              <div className="grid gap-4">
                {propRealizadas.map((emp) => (
                  <PropuestaCard
                    key={emp.id}
                    emparejamiento={emp}
                    onActualizado={(msg, actualizado) => {
                      setCambiosEmp((prev) => ({ ...prev, [actualizado.id]: actualizado }));
                      setToast(msg);
                    }}
                  />
                ))}
                {historialEntradas.map((ent) => (
                  <EntradaCard
                    key={ent.id}
                    entrada={ent}
                    ahora={ahora}
                    renovando={false}
                    error={null}
                    onEditarFranjas={() => {}}
                    onRenovar={() => {}}
                    onPedirCancelar={() => {}}
                  />
                ))}
              </div>
            </section>
          )}
        </div>
      )}

      {editandoFranjas && (
        <HojaEditarFranjas
          entrada={editandoFranjas}
          onCerrar={() => setEditandoFranjas(null)}
          onExito={(actualizada) => {
            setCambiosEntrada((prev) => ({ ...prev, [actualizada.id]: actualizada }));
            setEditandoFranjas(null);
            setToast(`Actualizaste tus franjas en ${actualizada.canalNombre} conservando tu lugar.`);
          }}
        />
      )}

      {cancelando && (
        <Dialogo
          abierto={true}
          onCerrar={() => setCancelando(null)}
          titulo={`¿Cancelar tu espera en ${cancelando.canalNombre}?`}
          pie={
            <>
              <Boton variante="secundario" onClick={() => setCancelando(null)} disabled={enviandoCancel}>
                Volver
              </Boton>
              <Boton
                variante="peligro"
                onClick={() => void handleConfirmarCancelar()}
                disabled={enviandoCancel}
                aria-busy={enviandoCancel || undefined}
              >
                {enviandoCancel ? "Cancelando…" : "Sí, cancelar espera"}
              </Boton>
            </>
          }
        >
          <p>
            Si salís de la cola perdés tu fecha de ingreso original. Si más adelante querés volver a esperar en este
            canal, vas a anotarte al final de la fila.
          </p>
        </Dialogo>
      )}

      <Toast mensaje={toast} onCerrar={() => setToast(null)} conLateral />
    </Pagina>
  );
}

function EntradaCard({
  entrada: e,
  ahora,
  renovando,
  error,
  onEditarFranjas,
  onRenovar,
  onPedirCancelar,
}: {
  entrada: EntradaResponse;
  ahora: number | null;
  renovando: boolean;
  error: string | null;
  onEditarFranjas: () => void;
  onRenovar: () => void;
  onPedirCancelar: () => void;
}) {
  const meta = META_ENTRADA[e.estado];
  const antiguedad = ahora !== null ? antiguedadDesde(e.fechaIngreso, ahora) : null;
  const editable = e.estado === "Esperando";

  return (
    <li className="list-none">
      <article
        aria-labelledby={`entrada-${e.id}`}
        className="grid gap-4 rounded-card bg-surface p-4 shadow-[0_0_0_1px_var(--color-line)] md:p-5 dark:shadow-none"
      >
        <div className="flex flex-wrap items-center gap-2">
          <Chip tono={meta.tono} icono={meta.icono}>
            {meta.etiqueta}
          </Chip>
          <Chip tono="neutro" icono={e.lado === "Estudiante" ? "cap" : "user"}>
            {e.lado === "Estudiante" ? "Como estudiante" : e.pacienteNombre ?? "Como paciente"}
          </Chip>
        </div>

        <div className="grid gap-1">
          <h3 id={`entrada-${e.id}`} className="text-title-3 text-ink [overflow-wrap:anywhere]">
            <Link href={`/canales/${e.canalId}`} className="text-ink no-underline hover:underline">
              {e.canalNombre}
            </Link>
          </h3>
          <p className="text-[15px] text-ink-2">
            En cola desde el{" "}
            <span className="font-medium text-ink">{formatFechaHoraCortaAR(e.fechaIngreso)}</span>
            {antiguedad ? ` (${antiguedad})` : ""} · Vence el{" "}
            <span className="font-medium text-ink">{formatFechaAR(e.venceEn)}</span> (hora AR)
          </p>
        </div>

        {e.lugar && (
          <p className="flex items-start gap-2 text-[15px] text-ink">
            <Icono nombre="pin" className="mt-0.5 size-[18px] text-ink-2" />
            <span className="min-w-0 [overflow-wrap:anywhere]">{e.lugar}</span>
          </p>
        )}

        <div className="grid gap-1.5">
          <p className="text-[14px] font-semibold text-ink-2">Franjas horarias (hora de Argentina)</p>
          <ul className="flex flex-wrap gap-2">
            {e.franjas.map((f) => (
              <li
                key={f.id}
                className="inline-flex items-center gap-1.5 rounded-control bg-surface-2 px-3 py-1.5 text-[14px] font-medium text-ink tabular-nums"
              >
                <Icono nombre="calendar" className="size-3.5 text-ink-2" />
                <span>
                  {ETIQUETA_DIA[f.diaSemana] ?? f.diaSemana} {horaCorta(f.horaInicio)}–{horaCorta(f.horaFin)}
                </span>
              </li>
            ))}
          </ul>
        </div>

        {e.estado === "EnPropuesta" && (
          <p className="text-[14px] text-ink-2">
            Esta entrada está vinculada a una propuesta activa arriba. Mientras no se resuelva no podés editar franjas ni
            cancelarla.
          </p>
        )}

        {error && (
          <Aviso tono="danger" titulo="No pudimos completar la acción.">
            {error}
          </Aviso>
        )}

        {editable && (
          <div className="flex flex-wrap items-center gap-2 pt-0.5">
            <Boton variante="secundario" tamano="sm" disabled={renovando} onClick={onEditarFranjas}>
              Editar franjas
            </Boton>
            <Boton
              variante="secundario"
              tamano="sm"
              disabled={renovando}
              aria-busy={renovando || undefined}
              onClick={onRenovar}
            >
              <Icono nombre="refresh" />
              {renovando ? "Renovando…" : "Renovar espera"}
            </Boton>
            <Boton variante="peligro" tamano="sm" disabled={renovando} onClick={onPedirCancelar}>
              Cancelar espera
            </Boton>
          </div>
        )}
      </article>
    </li>
  );
}

function EsqueletoCard() {
  return (
    <div
      aria-hidden="true"
      className="grid gap-4 rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none"
    >
      <div className="flex gap-2">
        <Esqueleto className="h-7 w-40 rounded-pill" />
        <Esqueleto className="h-7 w-28 rounded-pill" />
      </div>
      <div className="grid gap-2">
        <Esqueleto className="h-5 w-3/5" />
        <Esqueleto className="h-4 w-4/5" />
      </div>
      <div className="flex flex-wrap gap-2">
        <Esqueleto className="h-11 w-32 rounded-control" />
        <Esqueleto className="h-11 w-36 rounded-control" />
      </div>
    </div>
  );
}
