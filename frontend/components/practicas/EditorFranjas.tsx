"use client";

// Editor reutilizable de franjas horarias semanales (1 a 14, en hora de Argentina).
// Lo usan HojaAnotacion (al anotarse en un canal) y HojaEditarFranjas (desde /panel/espera).

import { DIAS_SEMANA, type DiaSemana } from "@/lib/disponibilidad";
import { duracionEnMinutos } from "@/lib/colas";
import { Boton } from "@/components/Boton";
import { Icono } from "@/components/Icono";
import { Field, Input, Select } from "@/components/ui";

export interface FranjaDraft {
  uid: number;
  diaSemana: DiaSemana;
  horaInicio: string;
  horaFin: string;
}

export const MAX_FRANJAS = 14;

export function horaFinInicial(duracionMinutos: number): string {
  const minutos = Math.min(22 * 60, 9 * 60 + Math.max(180, duracionMinutos));
  const h = String(Math.floor(minutos / 60)).padStart(2, "0");
  const m = String(minutos % 60).padStart(2, "0");
  return `${h}:${m}`;
}

export function errorDeFranja(f: FranjaDraft, minMinutos: number): string | null {
  if (!f.horaInicio || !f.horaFin) return "Completá las dos horas.";
  const dur = duracionEnMinutos(f.horaInicio, f.horaFin);
  if (dur <= 0) return "La hora de fin tiene que ser posterior a la de inicio.";
  if (dur < minMinutos) {
    return `Dura ${dur} min: este canal pide franjas de al menos ${minMinutos} min.`;
  }
  return null;
}

export function EditorFranjas({
  franjas,
  duracionMinutos,
  intentoEnviar,
  onActualizar,
  onAgregar,
  onQuitar,
}: {
  franjas: FranjaDraft[];
  duracionMinutos: number;
  intentoEnviar: boolean;
  onActualizar: (uid: number, patch: Partial<Omit<FranjaDraft, "uid">>) => void;
  onAgregar: () => void;
  onQuitar: (uid: number) => void;
}) {
  return (
    <fieldset className="grid gap-3">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <legend className="text-[15px] font-semibold text-ink">
          Franjas semanales disponibles ({franjas.length}/{MAX_FRANJAS})
        </legend>
      </div>
      <p className="-mt-1.5 text-[14px] leading-[1.4] text-ink-2">
        En hora de Argentina.{" "}
        {duracionMinutos > 1
          ? `Cada franja tiene que durar al menos ${duracionMinutos} minutos.`
          : "La hora de fin tiene que ser posterior a la de inicio."}
      </p>

      <div className="grid gap-3">
        {franjas.map((f, index) => {
          const errFranja = errorDeFranja(f, duracionMinutos);
          const mostrarErr = errFranja && (intentoEnviar || f.horaFin <= f.horaInicio);
          const idDia = `franja-dia-${f.uid}`;
          const idInicio = `franja-inicio-${f.uid}`;
          const idFin = `franja-fin-${f.uid}`;
          const idErr = `franja-err-${f.uid}`;

          return (
            <div key={f.uid} className="grid gap-3 rounded-notice bg-surface-2 p-3.5">
              <div className="flex items-center justify-between gap-2">
                <span className="text-[14px] font-semibold text-ink-2">Franja {index + 1}</span>
                {franjas.length > 1 && (
                  <button
                    type="button"
                    onClick={() => onQuitar(f.uid)}
                    aria-label={`Quitar franja ${index + 1}`}
                    className="inline-flex min-h-11 items-center gap-1.5 rounded-control px-2.5 text-[14px] font-semibold text-ink-2 hover:bg-surface-3 hover:text-ink"
                  >
                    <Icono nombre="x" className="size-4" />
                    Quitar
                  </button>
                )}
              </div>

              <Field label="Día" htmlFor={idDia}>
                <Select
                  id={idDia}
                  value={f.diaSemana}
                  onChange={(e) => onActualizar(f.uid, { diaSemana: e.target.value as DiaSemana })}
                >
                  {DIAS_SEMANA.map((d) => (
                    <option key={d.valor} value={d.valor}>
                      {d.etiqueta}
                    </option>
                  ))}
                </Select>
              </Field>

              <div className="grid grid-cols-2 items-start gap-3">
                <Field label="Desde" htmlFor={idInicio}>
                  <Input
                    id={idInicio}
                    type="time"
                    required
                    value={f.horaInicio}
                    onChange={(e) => onActualizar(f.uid, { horaInicio: e.target.value })}
                    aria-invalid={mostrarErr ? true : undefined}
                    aria-describedby={mostrarErr ? idErr : undefined}
                  />
                </Field>
                <Field label="Hasta" htmlFor={idFin}>
                  <Input
                    id={idFin}
                    type="time"
                    required
                    value={f.horaFin}
                    onChange={(e) => onActualizar(f.uid, { horaFin: e.target.value })}
                    aria-invalid={mostrarErr ? true : undefined}
                    aria-describedby={mostrarErr ? idErr : undefined}
                  />
                </Field>
              </div>

              {mostrarErr && (
                <p id={idErr} className="flex items-start gap-1.5 text-[14px] font-medium text-danger">
                  <Icono nombre="alert-circle" className="size-[18px]" />
                  {errFranja}
                </p>
              )}
            </div>
          );
        })}
      </div>

      {franjas.length < MAX_FRANJAS && (
        <Boton variante="secundario" tamano="sm" onClick={onAgregar} className="justify-self-start">
          <Icono nombre="plus" />
          Agregar otra franja
        </Boton>
      )}
    </fieldset>
  );
}
