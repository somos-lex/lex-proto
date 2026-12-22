"use client";

// Alta y baja de cuentas de facultad (solo Admin de LEX). ODO-01 / FRO-01 punto 7.

import { useEffect, useState } from "react";
import Link from "next/link";
import { RequireRole } from "@/components/RequireRole";
import { Boton } from "@/components/Boton";
import { Icono } from "@/components/Icono";
import { Aviso } from "@/components/ds/Aviso";
import { Chip } from "@/components/ds/Chip";
import { Cargando, Esqueleto, Vacio } from "@/components/ds/Estados";
import { HojaFormulario } from "@/components/panel/HojaFormulario";
import { Toast } from "@/components/ds/Toast";
import { Field, Input } from "@/components/ui";
import { EncabezadoPagina, Pagina } from "@/components/trabajo/Pagina";
import { ApiError } from "@/lib/api";
import {
  cambiarActivoUsuarioFacultad,
  crearUsuarioFacultad,
  listarUsuariosFacultad,
  type CrearUsuarioFacultadRequest,
  type UsuarioFacultad,
} from "@/lib/facultad";

export default function UsuariosFacultadPage() {
  return (
    <RequireRole roles={["Admin"]}>
      <UsuariosFacultad />
    </RequireRole>
  );
}

function fechaCorta(iso: string) {
  return new Intl.DateTimeFormat("es-AR", { dateStyle: "medium" }).format(new Date(iso));
}

function UsuariosFacultad() {
  const [usuarios, setUsuarios] = useState<UsuarioFacultad[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [version, setVersion] = useState(0);
  const [toast, setToast] = useState<string | null>(null);

  const [creando, setCreando] = useState(false);
  const [form, setForm] = useState<CrearUsuarioFacultadRequest>({
    email: "",
    nombreCompleto: "",
    telefono: "",
    passwordInicial: "",
  });
  const [guardando, setGuardando] = useState(false);
  const [errorForm, setErrorForm] = useState<string | null>(null);
  const [cambiandoId, setCambiandoId] = useState<number | null>(null);

  useEffect(() => {
    let cancelado = false;
    listarUsuariosFacultad()
      .then((data) => {
        if (!cancelado) {
          setUsuarios(data);
          setError(null);
        }
      })
      .catch((err) => {
        if (!cancelado)
          setError(err instanceof ApiError ? err.message : "No pudimos cargar las cuentas de facultad.");
      })
      .finally(() => {
        if (!cancelado) setLoading(false);
      });
    return () => {
      cancelado = true;
    };
  }, [version]);

  function recargar() {
    setLoading(true);
    setError(null);
    setVersion((v) => v + 1);
  }

  function abrirCrear() {
    setForm({ email: "", nombreCompleto: "", telefono: "", passwordInicial: "" });
    setErrorForm(null);
    setCreando(true);
  }

  async function onCrear(e: React.FormEvent) {
    e.preventDefault();
    if (guardando) return;
    const nombre = form.nombreCompleto.trim();
    const email = form.email.trim();
    if (!nombre || !email || !form.passwordInicial) {
      setErrorForm("Completá el nombre, el email y la contraseña inicial.");
      return;
    }
    if (form.passwordInicial.length < 6) {
      setErrorForm("La contraseña inicial tiene que tener al menos 6 caracteres.");
      return;
    }
    setGuardando(true);
    setErrorForm(null);
    try {
      const creado = await crearUsuarioFacultad({
        email,
        nombreCompleto: nombre,
        telefono: form.telefono?.trim() || undefined,
        passwordInicial: form.passwordInicial,
      });
      setUsuarios((actual) =>
        [...actual, { ...creado, activo: true, fechaRegistro: new Date().toISOString() }].sort((a, b) =>
          a.nombreCompleto.localeCompare(b.nombreCompleto, "es"),
        ),
      );
      setCreando(false);
      setToast(`Se creó la cuenta de ${creado.nombreCompleto}.`);
    } catch (err) {
      setErrorForm(err instanceof ApiError ? err.message : "No se pudo crear la cuenta. Probá de nuevo.");
    } finally {
      setGuardando(false);
    }
  }

  async function onCambiarActivo(u: UsuarioFacultad) {
    const nuevo = !u.activo;
    setCambiandoId(u.usuarioId);
    try {
      await cambiarActivoUsuarioFacultad(u.usuarioId, nuevo);
      setUsuarios((actual) =>
        actual.map((x) => (x.usuarioId === u.usuarioId ? { ...x, activo: nuevo } : x)),
      );
      setToast(nuevo ? `Se reactivó la cuenta de ${u.nombreCompleto}.` : `Se dio de baja la cuenta de ${u.nombreCompleto}.`);
    } catch (err) {
      setToast(err instanceof ApiError ? err.message : "No se pudo actualizar la cuenta.");
    } finally {
      setCambiandoId(null);
    }
  }

  return (
    <Pagina>
      <EncabezadoPagina
        titulo="Usuarios de facultad"
        bajada="Cuentas con acceso al panel de la facultad. Desde acá podés darlas de alta o de baja."
        antes={
          <div className="mb-2">
            <Link
              href="/panel/admin"
              className="inline-flex items-center gap-1.5 text-[15px] font-medium text-ink-2 hover:text-ink"
            >
              <Icono nombre="chev-r" className="size-4 rotate-180" />
              <span>Volver a ingresos</span>
            </Link>
          </div>
        }
        acciones={
        <Boton onClick={abrirCrear}>
            <Icono nombre="plus" className="size-4" />
            Nueva cuenta
        </Boton>
        }
      />

      {error && (
        <div className="mt-6">
          <Aviso
            tono="danger"
            titulo="No pudimos cargar las cuentas"
            acciones={
              <Boton variante="secundario" onClick={recargar}>
                Reintentar
              </Boton>
            }
          >
            {error}
          </Aviso>
        </div>
      )}

      <div className="mt-8">
        {loading ? (
          <Cargando etiqueta="Cargando cuentas de facultad">
            <div className="space-y-4">
              <Esqueleto className="h-24 rounded-card" />
              <Esqueleto className="h-24 rounded-card" />
            </div>
          </Cargando>
        ) : usuarios.length === 0 && !error ? (
          <Vacio
            icono="users"
            titulo="Todavía no hay cuentas de facultad"
            acciones={
              <Boton onClick={abrirCrear}>
                <Icono nombre="plus" className="size-4" />
                Crear la primera cuenta
              </Boton>
            }
          >
            Creá una cuenta para que la cátedra pueda publicar clases y ver inscriptos.
          </Vacio>
        ) : (
          <ul className="space-y-4">
            {usuarios.map((u) => (
              <li
                key={u.usuarioId}
                className="flex flex-col gap-4 rounded-card bg-surface p-5 shadow-[0_0_0_1px_var(--color-line)] dark:shadow-none sm:flex-row sm:items-start sm:justify-between"
              >
                <div className="min-w-0">
                  <div className="flex flex-wrap items-center gap-2">
                    <h2 className="text-base font-medium text-ink sm:text-[17px]">{u.nombreCompleto}</h2>
                    <Chip tono={u.activo ? "ok" : "neutro"} icono={u.activo ? "check" : "clock"}>
                      {u.activo ? "Activa" : "Dada de baja"}
                    </Chip>
                  </div>
                  <p className="text-[14px] text-ink-2">{u.email}</p>
                  <p className="mt-1 text-[14px] text-ink-3">Creada el {fechaCorta(u.fechaRegistro)}</p>
                </div>
                <div className="flex shrink-0">
                  <Boton
                    variante={u.activo ? "peligro" : "secundario"}
                    tamano="sm"
                    onClick={() => onCambiarActivo(u)}
                    disabled={cambiandoId === u.usuarioId}
                    aria-label={u.activo ? `Dar de baja a ${u.nombreCompleto}` : `Reactivar a ${u.nombreCompleto}`}
                  >
                    {cambiandoId === u.usuarioId ? "Guardando..." : u.activo ? "Dar de baja" : "Reactivar"}
                  </Boton>
                </div>
              </li>
            ))}
          </ul>
        )}
      </div>

      {creando && (
        <HojaFormulario
          titulo="Nueva cuenta de facultad"
          descripcion="La persona va a poder entrar al panel de Facultad con este email y esta contraseña."
          onCerrar={() => {
            if (!guardando) setCreando(false);
          }}
          onSubmit={onCrear}
          enviar="Crear cuenta"
          enviando={guardando}
          error={errorForm}
          errorTitulo="No se pudo crear la cuenta"
        >
          <div className="grid gap-4">
            <Field label="Nombre y apellido" htmlFor="fac-nombre">
              <Input
                id="fac-nombre"
                required
                maxLength={150}
                value={form.nombreCompleto}
                onChange={(e) => setForm((f) => ({ ...f, nombreCompleto: e.target.value }))}
                placeholder="Ej: Secretaría de Odontología"
                autoComplete="name"
              />
            </Field>
            <Field label="Email" htmlFor="fac-email">
              <Input
                id="fac-email"
                type="email"
                required
                maxLength={150}
                value={form.email}
                onChange={(e) => setForm((f) => ({ ...f, email: e.target.value }))}
                placeholder="nombre@facultad.edu.ar"
                autoComplete="email"
              />
            </Field>
            <Field label="Teléfono (opcional)" htmlFor="fac-tel">
              <Input
                id="fac-tel"
                type="tel"
                maxLength={30}
                value={form.telefono ?? ""}
                onChange={(e) => setForm((f) => ({ ...f, telefono: e.target.value }))}
                placeholder="Ej: 3624 000000"
                autoComplete="tel"
              />
            </Field>
            <Field
              label="Contraseña inicial"
              htmlFor="fac-pass"
              ayuda="Mínimo 6 caracteres. Quien reciba la cuenta puede cambiarla después."
            >
              <Input
                id="fac-pass"
                type="password"
                required
                minLength={6}
                maxLength={100}
                value={form.passwordInicial}
                onChange={(e) => setForm((f) => ({ ...f, passwordInicial: e.target.value }))}
                autoComplete="new-password"
              />
            </Field>
          </div>
        </HojaFormulario>
      )}

      <Toast mensaje={toast} onCerrar={() => setToast(null)} conLateral />
    </Pagina>
  );
}