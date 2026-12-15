"use client";

// Colas y sanciones del Banco de Turnos (Admin y AdminFacultad): a quién avisar a mano
// (el producto no manda emails), el historial de plantones y las suspensiones
// vigentes, con la opción de levantar una antes de tiempo.

import { useEffect, useState } from "react";
import Link from "next/link";
import { listarCanales, type CanalResponse } from "@/lib/colas";
import { useAuth } from "@/contexts/AuthContext";
import { RequireRole } from "@/components/RequireRole";
import { Icono } from "@/components/Icono";
import { EncabezadoPagina, Pagina } from "@/components/trabajo/Pagina";
import { PorAvisar } from "./PorAvisar";
import { Plantones } from "./Plantones";
import { Segmentado } from "./Segmentado";
import { Suspensiones } from "./Suspensiones";

type Seccion = "por-avisar" | "plantones" | "suspensiones";

const SECCIONES: { valor: Seccion; etiqueta: string }[] = [
  { valor: "por-avisar", etiqueta: "Por avisar" },
  { valor: "plantones", etiqueta: "Plantones" },
  { valor: "suspensiones", etiqueta: "Suspensiones" },
];

export default function ColasAdminPage() {
  return (
    <RequireRole roles={["Admin", "AdminFacultad"]}>
      <ColasAdmin />
    </RequireRole>
  );
}

function ColasAdmin() {
  const { hasRole } = useAuth();
  // "Ingresos" es solo del administrador de LEX: la cátedra vuelve al panel.
  const esAdminLex = hasRole("Admin");

  const [seccion, setSeccion] = useState<Seccion>("por-avisar");
  // Canales activos, para los selectores de filtro de Plantones y Suspensiones.
  // Si falla, los filtros quedan sin opciones: no bloquea el resto de la pantalla.
  const [canales, setCanales] = useState<CanalResponse[]>([]);

  useEffect(() => {
    let cancelado = false;
    listarCanales()
      .then((data) => {
        if (!cancelado) setCanales(data);
      })
      .catch(() => {
        // Silencioso a propósito: ver canales.lib.listarCanales arriba.
      });
    return () => {
      cancelado = true;
    };
  }, []);

  return (
    <Pagina>
      <EncabezadoPagina
        titulo="Colas y sanciones"
        bajada="A quién avisar a mano, el historial de plantones y las suspensiones vigentes del Banco de Turnos."
        antes={
          <div className="mb-2">
            <Link
              href={esAdminLex ? "/panel/admin" : "/panel"}
              className="inline-flex items-center gap-1.5 text-[15px] font-semibold text-ink-2 hover:text-ink"
            >
              <Icono nombre="chev-r" className="size-4 rotate-180" />
              <span>{esAdminLex ? "Volver a ingresos" : "Volver al panel"}</span>
            </Link>
          </div>
        }
      />

      <div className="mt-6">
        <Segmentado etiqueta="Sección" valor={seccion} onCambiar={setSeccion} opciones={SECCIONES} />
      </div>

      <div className="mt-6">
        {seccion === "por-avisar" && <PorAvisar />}
        {seccion === "plantones" && <Plantones canales={canales} />}
        {seccion === "suspensiones" && <Suspensiones canales={canales} />}
      </div>
    </Pagina>
  );
}