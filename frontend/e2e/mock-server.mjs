// Servidor HTTP mínimo (sin dependencias) que imita el backend de LEX para las
// pruebas visuales. Se usa en vez de `page.route()` porque buena parte de las
// rutas públicas son Server Components: su fetch corre en el proceso de Next.js
// (SSR/build), no en el navegador, así que `page.route()` no lo puede interceptar.
// Levantando este mock y apuntando NEXT_PUBLIC_API_URL (en build-time) hacia él,
// tanto el fetch de servidor como el de cliente llegan a las mismas fixtures
// estables, sin tocar la base real.
//
// Uso: node e2e/mock-server.mjs [puerto]
// Variable de entorno PORT también sirve para fijar el puerto.

import { createServer } from "node:http";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

const __dirname = dirname(fileURLToPath(import.meta.url));
const FIXTURES_DIR = join(__dirname, "fixtures");

function fx(nombre) {
  return JSON.parse(
    readFileSync(join(FIXTURES_DIR, `${nombre}.json`), "utf-8"),
  );
}

// Cargadas una sola vez al arrancar: las fixtures son estáticas por diseño.
const AUTH = fx("auth");
const IDENTIDAD = fx("identidad");
const SERVICIOS_LIST = fx("servicios-list");
const SERVICIO_DETALLE = {
  1: fx("servicio-detalle-1"),
  2: fx("servicio-detalle-2"),
  3: fx("servicio-detalle-3"),
};
const DISPONIBILIDAD = fx("disponibilidad");
const PORTAFOLIO = { 10: fx("portafolio-10") };
const MATERIAS = fx("materias");
const MATERIAS_HABILITADAS = fx("materias-habilitadas");
const PRACTICAS_DISPONIBLES = fx("practicas-disponibles");
const PRACTICA_DETALLE = { 1: fx("practica-1") };
const PRACTICAS_MIAS = fx("practicas-mias");
const TRABAJOS_SOFIA = fx("trabajos-mios-sofia");
const TRABAJOS_DIEGO = fx("trabajos-mios-diego");
const PACIENTES_DIEGO = fx("pacientes-diego");
const INSCRIPCIONES_DIEGO = fx("inscripciones-diego");
const CANALES = fx("canales");
const ENTRADAS_MIAS = fx("entradas-mias");
const EMPAREJAMIENTOS_MIAS = fx("emparejamientos-mias");
// --- Admin de colas (ticket 12, parte C: /panel/admin/colas) ---
const COLAS_ADMIN_PLANTONES = fx("colas-admin-plantones");
const COLAS_ADMIN_SUSPENSIONES = fx("colas-admin-suspensiones");
const COLAS_ADMIN_POR_AVISAR = fx("colas-admin-por-avisar");
const CARRERAS = fx("carreras");
// --- FRO-01 pieza 3: clases de diagnóstico (contrato de ODO-02) ---
const DIAGNOSTICOS = fx("diagnosticos");
const DIAGNOSTICOS_INSCRIPCIONES = fx("diagnosticos-inscripciones");
const USUARIOS_FACULTAD_SEED = [
  {
    usuarioId: 40,
    email: "facultad@demo.com",
    nombreCompleto: "Secretaría de Odontología",
    activo: true,
    fechaRegistro: "2026-06-01T09:00:00Z",
  },
  {
    usuarioId: 41,
    email: "clinica@demo.com",
    nombreCompleto: "Coordinación de Clínica",
    activo: false,
    fechaRegistro: "2026-08-15T09:00:00Z",
  },
];
// Igual que los canales: cada token trabaja sobre su propia copia, para que una
// prueba que crea cuentas no cambie lo que ven las demás en la misma corrida.
const USUARIOS_FACULTAD_POR_TOKEN = new Map();
function usuariosFacultadPara(req) {
  const token = req.headers["authorization"] ?? "__anon__";
  let estado = USUARIOS_FACULTAD_POR_TOKEN.get(token);
  if (!estado) {
    estado = structuredClone(USUARIOS_FACULTAD_SEED);
    USUARIOS_FACULTAD_POR_TOKEN.set(token, estado);
  }
  return estado;
}

// Token -> cuenta demo. Tokens falsos: el mock no valida JWT, solo distingue cuentas.
const TOKEN_A_CUENTA = {
  "mock-token-sofia": "sofia",
  "mock-token-diego": "diego",
  "mock-token-admin": "admin",
  "mock-token-facultad": "facultad",
};

function cuentaDe(req) {
  const auth = req.headers["authorization"];
  if (!auth?.startsWith("Bearer ")) return null;
  const token = auth.slice("Bearer ".length);
  // Un token de admin puede llevar un sufijo ("mock-token-admin-123"): cada sufijo trabaja
  // sobre su propia copia de los canales (ver canalesPara).
  if (token.startsWith("mock-token-admin")) return "admin";
  if (token.startsWith("mock-token-facultad")) return "facultad";
  return TOKEN_A_CUENTA[token] ?? null;
}

// Las altas, ediciones y activar/desactivar de un Admin se aplican sobre una copia propia
// (por token) de CANALES. Si mutaran la lista compartida, una prueba de admin corriendo en
// paralelo cambiaría lo que ven las pruebas visuales públicas de /practicas y /canales.
const CANALES_POR_ADMIN = new Map();
function canalesPara(req, cuenta) {
  if (!esAdminOFacultad(cuenta)) return CANALES;
  const token = req.headers["authorization"];
  if (!CANALES_POR_ADMIN.has(token))
    CANALES_POR_ADMIN.set(token, structuredClone(CANALES));
  return CANALES_POR_ADMIN.get(token);
}

const SUSPENSIONES_POR_TOKEN = new Map();
function suspensionesPara(req) {
  const token = req.headers["authorization"];
  if (!SUSPENSIONES_POR_TOKEN.has(token)) {
    SUSPENSIONES_POR_TOKEN.set(
      token,
      structuredClone(COLAS_ADMIN_SUSPENSIONES),
    );
  }
  return SUSPENSIONES_POR_TOKEN.get(token);
}

function entradasDeCuenta(cuenta) {
  if (Array.isArray(ENTRADAS_MIAS))
    return cuenta === "sofia" ? ENTRADAS_MIAS : [];
  return ENTRADAS_MIAS[cuenta] ?? [];
}

function emparejamientosDeCuenta(cuenta) {
  if (Array.isArray(EMPAREJAMIENTOS_MIAS))
    return cuenta === "sofia" ? EMPAREJAMIENTOS_MIAS : [];
  return EMPAREJAMIENTOS_MIAS[cuenta] ?? [];
}

// Admin 12B (/panel/admin/canales): cuentas con rol Admin o AdminFacultad.
function esAdminOFacultad(cuenta) {
  const roles = cuenta != null ? (AUTH[cuenta]?.usuario.roles ?? []) : [];
  return roles.includes("Admin") || roles.includes("AdminFacultad");
}

// Admin y AdminFacultad trabajan sobre una copia propia (por token): publicar, editar o cancelar
// no cambia lo que ven las demás pruebas, que corren en paralelo.
const DIAGNOSTICOS_POR_TOKEN = new Map();
function estadoDiagnosticos(req, cuenta) {
  if (!esAdminOFacultad(cuenta))
    return { clases: DIAGNOSTICOS, inscripciones: DIAGNOSTICOS_INSCRIPCIONES };
  const token = req.headers["authorization"];
  if (!DIAGNOSTICOS_POR_TOKEN.has(token)) {
    DIAGNOSTICOS_POR_TOKEN.set(token, {
      clases: structuredClone(DIAGNOSTICOS),
      inscripciones: structuredClone(DIAGNOSTICOS_INSCRIPCIONES),
    });
  }
  return DIAGNOSTICOS_POR_TOKEN.get(token);
}

function estaAbierta(c) {
  const ahora = Date.now();
  return (
    c.estado === "Publicada" &&
    Date.parse(c.inscripcionDesde) <= ahora &&
    ahora <= Date.parse(c.inscripcionHasta) &&
    Date.parse(c.fechaHoraInicio) > ahora
  );
}

// Devuelve el cuerpo del 400 o null si está bien. Reglas de ODO-02: cupo > 0 y
// inscripcionDesde < inscripcionHasta <= fechaHoraInicio.
function validarClase(body) {
  if (!String(body.titulo ?? "").trim())
    return { errors: { Titulo: ["El título es obligatorio."] } };
  if (!String(body.lugar ?? "").trim())
    return { errors: { Lugar: ["El lugar es obligatorio."] } };
  if (!(Number(body.duracionMinutos) > 0))
    return { error: "La duración tiene que ser mayor a cero." };
  if (!Number.isInteger(Number(body.cupo)) || Number(body.cupo) < 1) {
    return { error: "El cupo tiene que ser mayor a cero." };
  }
  const inicio = Date.parse(body.fechaHoraInicio);
  const desde = Date.parse(body.inscripcionDesde);
  const hasta = Date.parse(body.inscripcionHasta);
  if ([inicio, desde, hasta].some(Number.isNaN))
    return { error: "Revisá las fechas: alguna no es válida." };
  if (!(Number(body.carreraId) > 0))
    return { error: "Elegí una carrera válida." };
  if (!(desde < hasta && hasta <= inicio)) {
    return {
      error:
        "Las inscripciones tienen que abrir antes de cerrar, y cerrar antes de que empiece la clase.",
    };
  }
  return null;
}

function json(res, status, body) {
  const texto = body === undefined ? "" : JSON.stringify(body);
  res.writeHead(status, {
    "Content-Type": "application/json; charset=utf-8",
    "Access-Control-Allow-Origin": "*",
    "Access-Control-Allow-Headers":
      "Content-Type, Authorization, x-mock-suspension",
    "Access-Control-Allow-Methods": "GET, POST, PUT, DELETE, OPTIONS",
  });
  res.end(texto);
}

function leerCuerpo(req) {
  return new Promise((resolve) => {
    let datos = "";
    req.on("data", (chunk) => (datos += chunk));
    req.on("end", () => {
      try {
        resolve(datos ? JSON.parse(datos) : {});
      } catch {
        resolve({});
      }
    });
  });
}

function minutosDe(hhmmss) {
  const [h, m] = String(hhmmss ?? "")
    .split(":")
    .map(Number);
  if (Number.isNaN(h) || Number.isNaN(m)) return -1;
  return h * 60 + m;
}

function validarFranjas(franjas, minMinutos) {
  if (!Array.isArray(franjas) || franjas.length === 0) {
    return "Tenés que indicar al menos una franja horaria.";
  }
  if (franjas.length > 14) {
    return "No podés cargar más de 14 franjas horarias.";
  }
  for (const f of franjas) {
    const ini = minutosDe(f.horaInicio);
    const fin = minutosDe(f.horaFin);
    if (ini < 0 || fin < 0 || fin <= ini) {
      return `La franja ${f.diaSemana} no es válida: la hora de fin tiene que ser posterior a la de inicio.`;
    }
    if (fin - ini < minMinutos) {
      return `La franja ${f.diaSemana} dura ${fin - ini} min: este canal necesita franjas de al menos ${minMinutos} min.`;
    }
  }
  return null;
}

const server = createServer(async (req, res) => {
  if (req.method === "OPTIONS") {
    res.writeHead(204, {
      "Access-Control-Allow-Origin": "*",
      "Access-Control-Allow-Headers":
        "Content-Type, Authorization, x-mock-suspension",
      "Access-Control-Allow-Methods": "GET, POST, PUT, DELETE, OPTIONS",
    });
    res.end();
    return;
  }

  const url = new URL(req.url ?? "/", "http://localhost");
  const ruta = url.pathname;
  const cuenta = cuentaDe(req);

  // --- Auth ---
  if (req.method === "POST" && ruta === "/api/auth/login") {
    const body = await leerCuerpo(req);
    const entrada = Object.values(AUTH).find(
      (a) => a.usuario.email === body.email,
    );
    if (!entrada) return json(res, 401, { error: "Credenciales inválidas." });
    return json(res, 200, entrada);
  }

  if (req.method === "GET" && ruta === "/api/perfil/yo") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    return json(res, 200, IDENTIDAD[cuenta]);
  }

  // --- Servicios (públicos) ---
  if (req.method === "GET" && ruta === "/api/servicios") {
    return json(res, 200, SERVICIOS_LIST);
  }
  const mServicio = ruta.match(/^\/api\/servicios\/(\d+)$/);
  if (req.method === "GET" && mServicio) {
    const detalle = SERVICIO_DETALLE[mServicio[1]];
    if (!detalle) return json(res, 404, { error: "Servicio no encontrado." });
    return json(res, 200, detalle);
  }

  // --- Disponibilidad ---
  if (req.method === "GET" && ruta === "/api/disponibilidad/mia") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    return json(res, 200, DISPONIBILIDAD);
  }
  if (
    req.method === "GET" &&
    /^\/api\/disponibilidad\/estudiante\/\d+$/.test(ruta)
  ) {
    return json(res, 200, DISPONIBILIDAD);
  }

  // --- Portafolio / estudiantes ---
  const mPortafolio = ruta.match(/^\/api\/estudiantes\/(\d+)\/portafolio$/);
  if (req.method === "GET" && mPortafolio) {
    const portafolio = PORTAFOLIO[mPortafolio[1]];
    if (!portafolio)
      return json(res, 404, { error: "Estudiante no encontrado." });
    return json(res, 200, portafolio);
  }
  // --- Catálogo: carreras (público; lo usa el selector de la pantalla de la facultad) ---
  if (req.method === "GET" && ruta === "/api/catalogo/carreras")
    return json(res, 200, CARRERAS);
  // --- Banco de Turnos ---
  if (req.method === "GET" && ruta === "/api/materias")
    return json(res, 200, MATERIAS);
  if (req.method === "GET" && ruta === "/api/materias/habilitadas") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    return json(res, 200, MATERIAS_HABILITADAS);
  }
  if (req.method === "GET" && ruta === "/api/practicas/disponibles")
    return json(res, 200, PRACTICAS_DISPONIBLES);
  if (req.method === "GET" && ruta === "/api/practicas/mias") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    return json(res, 200, PRACTICAS_MIAS);
  }
  const mPractica = ruta.match(/^\/api\/practicas\/(\d+)$/);
  if (req.method === "GET" && mPractica) {
    const detalle = PRACTICA_DETALLE[mPractica[1]];
    if (!detalle) return json(res, 404, { error: "Turno no encontrado." });
    return json(res, 200, detalle);
  }
  if (req.method === "GET" && ruta === "/api/inscripciones/mias") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    return json(res, 200, cuenta === "diego" ? INSCRIPCIONES_DIEGO : []);
  }

  // --- Colas: Canales y Entradas ---
  if (req.method === "GET" && ruta === "/api/canales") {
    const carreraParam = url.searchParams.get("carreraId");
    const carreraId = carreraParam ? Number.parseInt(carreraParam, 10) : null;
    // Admin 12B: incluirInactivos requiere Admin o AdminFacultad (CanalController.Listar
    // acepta los dos roles); para cualquier otra cuenta se ignora.
    const incluirInactivos =
      url.searchParams.get("incluirInactivos") === "true" &&
      esAdminOFacultad(cuenta);
    const lista = canalesPara(req, cuenta).filter(
      (c) =>
        (incluirInactivos || c.activo) &&
        (!carreraId || c.carreraId === carreraId),
    );
    return json(res, 200, lista);
  }
  const mCanal = ruta.match(/^\/api\/canales\/(\d+)$/);
  if (req.method === "GET" && mCanal) {
    const canal = canalesPara(req, cuenta).find(
      (c) => c.id === Number(mCanal[1]) && c.activo,
    );
    if (!canal)
      return json(res, 404, { error: `No existe el canal ${mCanal[1]}.` });
    return json(res, 200, canal);
  }
  const mColaEst = ruta.match(/^\/api\/canales\/(\d+)\/cola\/estudiante$/);
  if (req.method === "POST" && mColaEst) {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    if (!AUTH[cuenta].usuario.roles.includes("Estudiante")) {
      return json(res, 403, {
        error: "Solo estudiantes pueden anotarse de este lado.",
      });
    }
    const canal = CANALES.find((c) => c.id === Number(mColaEst[1]) && c.activo);
    if (!canal)
      return json(res, 404, { error: `No existe el canal ${mColaEst[1]}.` });
    const body = await leerCuerpo(req);
    const lugar = String(body.lugar ?? "").trim();
    if (!lugar)
      return json(res, 400, { error: "El campo Lugar es obligatorio." });
    if (
      lugar.includes("__SUSPENSION__") ||
      req.headers["x-mock-suspension"] === "1"
    ) {
      return json(res, 400, {
        error: `Tenés una suspensión vigente en el canal '${canal.nombre}' hasta el 26/12/2026 14:30 por acumulación de plantones; vas a poder volver a anotarte después de esa fecha.`,
      });
    }
    const errFranjas = validarFranjas(body.franjas, canal.duracionMinutos);
    if (errFranjas) return json(res, 400, { error: errFranjas });
    return json(res, 201, {
      id: 201,
      canalId: canal.id,
      canalNombre: canal.nombre,
      lado: "Estudiante",
      estado: "Esperando",
      fechaIngreso: "2026-11-26T23:30:00Z",
      venceEn: "2027-01-10T23:30:00Z",
      lugar,
      pacienteId: null,
      pacienteNombre: null,
      requisitosAceptados: null,
      fechaAceptacionRequisitos: null,
      franjas: body.franjas.map((f, idx) => ({ id: idx + 1, ...f })),
    });
  }
  const mColaPac = ruta.match(/^\/api\/canales\/(\d+)\/cola\/paciente$/);
  if (req.method === "POST" && mColaPac) {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    if (!AUTH[cuenta].usuario.roles.includes("Cliente")) {
      return json(res, 403, {
        error: "Solo clientes pueden anotar pacientes.",
      });
    }
    const canal = CANALES.find((c) => c.id === Number(mColaPac[1]) && c.activo);
    if (!canal)
      return json(res, 404, { error: `No existe el canal ${mColaPac[1]}.` });
    if (req.headers["x-mock-suspension"] === "1") {
      return json(res, 400, {
        error: `Tenés una suspensión vigente en el canal '${canal.nombre}' hasta el 26/12/2026 14:30 por acumulación de plantones; vas a poder volver a anotarte después de esa fecha.`,
      });
    }
    const body = await leerCuerpo(req);
    const pacientesCuenta = cuenta === "diego" ? PACIENTES_DIEGO : [];
    const paciente = pacientesCuenta.find(
      (p) => p.id === Number(body.pacienteId),
    );
    if (!paciente)
      return json(res, 404, {
        error: `No existe el paciente ${body.pacienteId}.`,
      });
    if (paciente.tipo !== canal.tipoPaciente) {
      return json(res, 400, {
        error: `Este canal requiere un paciente ${canal.tipoPaciente} y '${paciente.nombreCompleto}' es ${paciente.tipo}.`,
      });
    }
    if (!body.requisitosAceptados) {
      return json(res, 400, {
        error:
          "Tenés que aceptar los requisitos previos del canal para anotarte.",
      });
    }
    const errFranjas = validarFranjas(body.franjas, canal.duracionMinutos);
    if (errFranjas) return json(res, 400, { error: errFranjas });
    return json(res, 201, {
      id: 202,
      canalId: canal.id,
      canalNombre: canal.nombre,
      lado: "Paciente",
      estado: "Esperando",
      fechaIngreso: "2026-11-26T23:30:00Z",
      venceEn: "2027-01-10T23:30:00Z",
      lugar: null,
      pacienteId: paciente.id,
      pacienteNombre: paciente.nombreCompleto,
      requisitosAceptados: true,
      fechaAceptacionRequisitos: "2026-11-26T23:30:00Z",
      franjas: body.franjas.map((f, idx) => ({ id: idx + 1, ...f })),
    });
  }
  if (req.method === "GET" && ruta === "/api/cola/mias") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    return json(res, 200, entradasDeCuenta(cuenta));
  }
  const mColaFranjas = ruta.match(/^\/api\/cola\/(\d+)\/franjas$/);
  if (req.method === "PUT" && mColaFranjas) {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    const entrada = entradasDeCuenta(cuenta).find(
      (e) => e.id === Number(mColaFranjas[1]),
    );
    if (!entrada)
      return json(res, 404, { error: "No encontramos esa anotación en cola." });
    if (entrada.estado !== "Esperando") {
      return json(res, 400, {
        error:
          "Solo podés modificar las franjas mientras estás esperando en la cola.",
      });
    }
    const canal = CANALES.find((c) => c.id === entrada.canalId);
    const body = await leerCuerpo(req);
    const errFranjas = validarFranjas(
      body.franjas,
      canal?.duracionMinutos ?? 1,
    );
    if (errFranjas) return json(res, 400, { error: errFranjas });
    return json(res, 200, {
      ...entrada,
      franjas: body.franjas.map((f, idx) => ({ id: 900 + idx, ...f })),
    });
  }
  const mColaRenovar = ruta.match(/^\/api\/cola\/(\d+)\/renovar$/);
  if (req.method === "POST" && mColaRenovar) {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    const entrada = entradasDeCuenta(cuenta).find(
      (e) => e.id === Number(mColaRenovar[1]),
    );
    if (!entrada)
      return json(res, 404, { error: "No encontramos esa anotación en cola." });
    if (entrada.estado !== "Esperando") {
      return json(res, 400, {
        error:
          "Solo podés renovar una anotación mientras estás esperando en la cola.",
      });
    }
    const venceMs =
      new Date(entrada.venceEn).getTime() + 45 * 24 * 60 * 60 * 1000;
    return json(res, 200, {
      ...entrada,
      venceEn: new Date(venceMs).toISOString(),
    });
  }
  const mColaCancelar = ruta.match(/^\/api\/cola\/(\d+)\/cancelar$/);
  if (req.method === "POST" && mColaCancelar) {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    const entrada = entradasDeCuenta(cuenta).find(
      (e) => e.id === Number(mColaCancelar[1]),
    );
    if (!entrada)
      return json(res, 404, { error: "No encontramos esa anotación en cola." });
    if (entrada.estado !== "Esperando") {
      return json(res, 400, {
        error:
          "Solo podés cancelar una anotación mientras estás esperando en la cola.",
      });
    }
    return json(res, 200, {
      ...entrada,
      estado: "Cancelada",
    });
  }

  // --- Colas: Emparejamientos ---
  if (req.method === "GET" && ruta === "/api/emparejamientos/mios") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    return json(res, 200, emparejamientosDeCuenta(cuenta));
  }
  const mEmpAceptar = ruta.match(/^\/api\/emparejamientos\/(\d+)\/aceptar$/);
  if (req.method === "POST" && mEmpAceptar) {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    const emp = emparejamientosDeCuenta(cuenta).find(
      (e) => e.id === Number(mEmpAceptar[1]),
    );
    if (!emp)
      return json(res, 404, { error: "No encontramos ese emparejamiento." });
    if (emp.estado !== "PendienteAceptacion") {
      return json(res, 400, {
        error: "Solo podés aceptar una propuesta pendiente.",
      });
    }
    const confirma = Boolean(emp.aceptoElOtro);
    return json(res, 200, {
      ...emp,
      acepte: true,
      estado: confirma ? "Confirmado" : "PendienteAceptacion",
      reconfirmarHasta: confirma
        ? "2026-12-13T17:00:00Z"
        : emp.reconfirmarHasta,
      practicaClinicaId: confirma ? 1 : emp.practicaClinicaId,
    });
  }
  const mEmpRechazar = ruta.match(/^\/api\/emparejamientos\/(\d+)\/rechazar$/);
  if (req.method === "POST" && mEmpRechazar) {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    const emp = emparejamientosDeCuenta(cuenta).find(
      (e) => e.id === Number(mEmpRechazar[1]),
    );
    if (!emp)
      return json(res, 404, { error: "No encontramos ese emparejamiento." });
    if (emp.estado !== "PendienteAceptacion") {
      return json(res, 400, {
        error: "Solo podés rechazar una propuesta pendiente de aceptación.",
      });
    }
    return json(res, 200, {
      ...emp,
      estado: "Caido",
      motivoCaida: "Rechazado",
      parteResponsable: emp.lado,
    });
  }
  const mEmpReconfirmar = ruta.match(
    /^\/api\/emparejamientos\/(\d+)\/reconfirmar$/,
  );
  if (req.method === "POST" && mEmpReconfirmar) {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    const emp = emparejamientosDeCuenta(cuenta).find(
      (e) => e.id === Number(mEmpReconfirmar[1]),
    );
    if (!emp)
      return json(res, 404, { error: "No encontramos ese emparejamiento." });
    if (emp.estado !== "Confirmado") {
      return json(res, 400, {
        error: "Solo podés reconfirmar un emparejamiento confirmado.",
      });
    }
    return json(res, 200, {
      ...emp,
      reconfirme: true,
    });
  }

  // --- Admin: cuentas de facultad (ODO-01) ---
  if (req.method === "GET" && ruta === "/api/admin/facultad/usuarios") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    if (!AUTH[cuenta]?.usuario?.roles.includes("Admin"))
      return json(res, 403, { error: "Solo un Admin puede gestionar cuentas de facultad." });
    return json(res, 200, usuariosFacultadPara(req));
  }
  if (req.method === "POST" && ruta === "/api/admin/facultad/usuarios") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    if (!AUTH[cuenta]?.usuario?.roles.includes("Admin"))
      return json(res, 403, { error: "Solo un Admin puede gestionar cuentas de facultad." });
    const body = await leerCuerpo(req);
    const email = String(body.email ?? "").trim();
    const nombre = String(body.nombreCompleto ?? "").trim();
    const pass = String(body.passwordInicial ?? "");
    if (!email || !nombre || !pass)
      return json(res, 400, { error: "Faltan datos obligatorios de la cuenta." });
    if (pass.length < 6)
      return json(res, 400, { error: "La contraseña inicial tiene que tener al menos 6 caracteres." });
    const lista = usuariosFacultadPara(req);
    if (lista.some((u) => u.email.toLowerCase() === email.toLowerCase())) {
      return json(res, 400, { error: `Ya existe una cuenta con el email '${email}'. Usá otro email.` });
    }
    const nuevo = {
      usuarioId: Math.max(40, ...lista.map((u) => u.usuarioId)) + 1,
      email,
      nombreCompleto: nombre,
      activo: true,
      fechaRegistro: "2026-12-10T10:00:00Z",
    };
    lista.push(nuevo);
    return json(res, 201, { usuarioId: nuevo.usuarioId, email: nuevo.email, nombreCompleto: nuevo.nombreCompleto, roles: ["AdminFacultad"] });
  }
  const mFacActivo = ruta.match(/^\/api\/admin\/facultad\/usuarios\/(\d+)\/activo$/);
  if (req.method === "PUT" && mFacActivo) {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    if (!AUTH[cuenta]?.usuario?.roles.includes("Admin"))
      return json(res, 403, { error: "Solo un Admin puede gestionar cuentas de facultad." });
    const lista = usuariosFacultadPara(req);
    const usuario = lista.find((u) => u.usuarioId === Number(mFacActivo[1]));
    if (!usuario)
      return json(res, 404, { error: `No existe una cuenta de facultad con id ${mFacActivo[1]}.` });
    const body = await leerCuerpo(req);
    if (typeof body.activo !== "boolean")
      return json(res, 400, { error: "Falta indicar si la cuenta queda activa (activo: true o false)." });
    usuario.activo = body.activo;
    return json(res, 204);
  }

  // --- Admin 12B: alta, edición y activar/desactivar de canales ---
  // (/panel/admin/canales; lib/canalesAdmin.ts). Bloque propio: muta CANALES en memoria
  // para que la bandeja refleje los cambios en la misma corrida del mock. Reglas
  // espejadas de CanalService: materia activa para crear, nombre único por materia,
  // duración entre 15 y 480 min, la materia no se puede cambiar al editar.
  const canales = canalesPara(req, cuenta);
  if (req.method === "POST" && ruta === "/api/canales") {
    if (!esAdminOFacultad(cuenta))
      return json(res, 403, {
        error: "Solo un Admin o AdminFacultad puede crear canales.",
      });
    const body = await leerCuerpo(req);
    const materia = MATERIAS.find((m) => m.id === Number(body.materiaId));
    if (!materia || !materia.activa) {
      return json(res, 400, {
        error: `La materia ${body.materiaId} no existe o no está activa. Elegí una materia activa para crear el canal.`,
      });
    }
    const nombre = String(body.nombre ?? "").trim();
    if (!nombre)
      return json(res, 400, { error: "El campo Nombre es obligatorio." });
    const duracionMinutos = Number(body.duracionMinutos);
    if (
      !Number.isFinite(duracionMinutos) ||
      duracionMinutos < 15 ||
      duracionMinutos > 480
    ) {
      return json(res, 400, {
        error: "La duración tiene que estar entre 15 y 480 minutos.",
      });
    }
    if (
      canales.some(
        (c) =>
          c.materiaId === materia.id &&
          c.nombre.toLowerCase() === nombre.toLowerCase(),
      )
    ) {
      return json(res, 400, {
        error: `Ya existe un canal '${nombre}' en esa materia. Elegí otro nombre.`,
      });
    }
    const nuevo = {
      id: Math.max(0, ...canales.map((c) => c.id)) + 1,
      materiaId: materia.id,
      materiaNombre: materia.nombre,
      carreraId: materia.carreraId,
      carreraNombre: materia.carreraNombre,
      nombre,
      tipoPaciente: body.tipoPaciente,
      duracionMinutos,
      requisitosPrevios: body.requisitosPrevios?.trim() || null,
      activo: true,
      estudiantesEsperando: 0,
      pacientesEsperando: 0,
    };
    canales.push(nuevo);
    return json(res, 201, nuevo);
  }
  const mCanalEditar = ruta.match(/^\/api\/canales\/(\d+)$/);
  if (req.method === "PUT" && mCanalEditar) {
    if (!esAdminOFacultad(cuenta))
      return json(res, 403, {
        error: "Solo un Admin o AdminFacultad puede editar canales.",
      });
    const canal = canales.find((c) => c.id === Number(mCanalEditar[1]));
    if (!canal)
      return json(res, 404, {
        error: `No existe el canal ${mCanalEditar[1]}.`,
      });
    const body = await leerCuerpo(req);
    const nombre = String(body.nombre ?? "").trim();
    if (!nombre)
      return json(res, 400, { error: "El campo Nombre es obligatorio." });
    const duracionMinutos = Number(body.duracionMinutos);
    if (
      !Number.isFinite(duracionMinutos) ||
      duracionMinutos < 15 ||
      duracionMinutos > 480
    ) {
      return json(res, 400, {
        error: "La duración tiene que estar entre 15 y 480 minutos.",
      });
    }
    if (
      canales.some(
        (c) =>
          c.id !== canal.id &&
          c.materiaId === canal.materiaId &&
          c.nombre.toLowerCase() === nombre.toLowerCase(),
      )
    ) {
      return json(res, 400, {
        error: `Ya existe un canal '${nombre}' en esa materia. Elegí otro nombre.`,
      });
    }
    canal.nombre = nombre;
    canal.tipoPaciente = body.tipoPaciente;
    canal.duracionMinutos = duracionMinutos;
    canal.requisitosPrevios = body.requisitosPrevios?.trim() || null;
    return json(res, 200, canal);
  }
  const mCanalActivar = ruta.match(/^\/api\/canales\/(\d+)\/activar$/);
  if (req.method === "POST" && mCanalActivar) {
    if (!esAdminOFacultad(cuenta))
      return json(res, 403, {
        error: "Solo un Admin o AdminFacultad puede activar canales.",
      });
    const canal = canales.find((c) => c.id === Number(mCanalActivar[1]));
    if (!canal)
      return json(res, 404, {
        error: `No existe el canal ${mCanalActivar[1]}.`,
      });
    canal.activo = true;
    return json(res, 200, canal);
  }
  const mCanalDesactivar = ruta.match(/^\/api\/canales\/(\d+)\/desactivar$/);
  if (req.method === "POST" && mCanalDesactivar) {
    if (!esAdminOFacultad(cuenta))
      return json(res, 403, {
        error: "Solo un Admin o Admin de la Facultad puede desactivar canales.",
      });
    const canal = canales.find((c) => c.id === Number(mCanalDesactivar[1]));
    if (!canal)
      return json(res, 404, {
        error: `No existe el canal ${mCanalDesactivar[1]}.`,
      });
    canal.activo = false;
    return json(res, 200, canal);
  }

  // --- Trabajos ---
  if (req.method === "GET" && ruta === "/api/trabajos/mios") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    return json(res, 200, cuenta === "sofia" ? TRABAJOS_SOFIA : TRABAJOS_DIEGO);
  }

  // --- Pacientes ---
  if (req.method === "GET" && ruta === "/api/pacientes") {
    if (!cuenta) return json(res, 401, { error: "No autenticado." });
    return json(res, 200, cuenta === "diego" ? PACIENTES_DIEGO : []);
  }

  // --- Admin de colas (ticket 12, parte C: /panel/admin/colas "Colas y sanciones") ---
  // Bloque propio: agrega plantones, suspensiones (contrato de la parte A, en paralelo)
  // y por-avisar. No toca las rutas de arriba.
  function requiereAdminOFacultad() {
    if (!cuenta) return (json(res, 401, { error: "No autenticado." }), true);
    const roles = AUTH[cuenta].usuario.roles;
    if (!roles.includes("Admin") && !roles.includes("AdminFacultad")) {
      return (
        json(res, 403, {
          error: "Esta acción es solo para cuentas de administrador.",
        }),
        true
      );
    }
    return false;
  }

  if (req.method === "GET" && ruta === "/api/admin/colas/plantones") {
    if (requiereAdminOFacultad()) return;
    const canalId = url.searchParams.get("canalId");
    const usuarioId = url.searchParams.get("usuarioId");
    const pagina = Math.max(
      1,
      Number.parseInt(url.searchParams.get("pagina") ?? "1", 10) || 1,
    );
    const tamano = Math.max(
      1,
      Number.parseInt(url.searchParams.get("tamano") ?? "20", 10) || 20,
    );
    let items = COLAS_ADMIN_PLANTONES;
    if (canalId) items = items.filter((p) => p.canalId === Number(canalId));
    if (usuarioId)
      items = items.filter((p) => p.usuarioId === Number(usuarioId));
    const total = items.length;
    const desde = (pagina - 1) * tamano;
    return json(res, 200, {
      items: items.slice(desde, desde + tamano),
      total,
      pagina,
      tamano,
    });
  }

  if (req.method === "GET" && ruta === "/api/admin/colas/suspensiones") {
    if (requiereAdminOFacultad()) return;
    const canalId = url.searchParams.get("canalId");
    const usuarioId = url.searchParams.get("usuarioId");
    const soloVigentes =
      (url.searchParams.get("soloVigentes") ?? "true") !== "false";
    const pagina = Math.max(
      1,
      Number.parseInt(url.searchParams.get("pagina") ?? "1", 10) || 1,
    );
    const tamano = Math.max(
      1,
      Number.parseInt(url.searchParams.get("tamano") ?? "20", 10) || 20,
    );
    let items = suspensionesPara(req);
    if (soloVigentes) items = items.filter((s) => s.vigente);
    if (canalId) items = items.filter((s) => s.canalId === Number(canalId));
    if (usuarioId)
      items = items.filter((s) => s.usuarioId === Number(usuarioId));
    const total = items.length;
    const desde = (pagina - 1) * tamano;
    return json(res, 200, {
      items: items.slice(desde, desde + tamano),
      total,
      pagina,
      tamano,
    });
  }

  const mLevantarSuspension = ruta.match(
    /^\/api\/admin\/suspensiones\/(\d+)\/levantar$/,
  );
  if (req.method === "POST" && mLevantarSuspension) {
    if (requiereAdminOFacultad()) return;
    const suspension = suspensionesPara(req).find(
      (s) => s.id === Number(mLevantarSuspension[1]),
    );
    if (!suspension)
      return json(res, 404, {
        error: `No existe la suspensión ${mLevantarSuspension[1]}.`,
      });
    if (!suspension.vigente) {
      return json(res, 400, {
        error: "Esta suspensión ya no está vigente: no hace falta levantarla.",
      });
    }
    const levantadaEn = new Date().toISOString();
    suspension.vigente = false;
    suspension.levantadaPorUsuarioId = AUTH[cuenta].usuario.usuarioId;
    suspension.levantadaPorNombre = AUTH[cuenta].usuario.nombreCompleto;
    suspension.levantadaEn = levantadaEn;
    return json(res, 200, {
      id: suspension.id,
      usuarioId: suspension.usuarioId,
      usuarioNombre: suspension.usuarioNombre,
      canalId: suspension.canalId,
      canalNombre: suspension.canalNombre,
      fechaCreacion: suspension.fechaCreacion,
      hasta: suspension.hasta,
      levantadaPorUsuarioId: suspension.levantadaPorUsuarioId,
      levantadaPorNombre: suspension.levantadaPorNombre,
      levantadaEn: suspension.levantadaEn,
    });
  }

  if (req.method === "GET" && ruta === "/api/admin/colas/por-avisar") {
    if (requiereAdminOFacultad()) return;
    const horas =
      Number.parseInt(url.searchParams.get("horas") ?? "24", 10) || 24;
    const ahoraMs = Date.now();
    const conFecha = (horasDesdeAhora) =>
      new Date(ahoraMs + horasDesdeAhora * 3_600_000).toISOString();
    const propuestasPorVencer = COLAS_ADMIN_POR_AVISAR.propuestasPorVencer
      .filter(
        (p) =>
          p.horasHastaVenceAceptacion > 0 &&
          p.horasHastaVenceAceptacion <= horas,
      )
      .map(({ horasHastaPropuesta, horasHastaVenceAceptacion, ...resto }) => ({
        ...resto,
        fechaHoraPropuesta: conFecha(horasHastaPropuesta),
        venceAceptacionEn: conFecha(horasHastaVenceAceptacion),
      }));
    const reconfirmacionesProximas =
      COLAS_ADMIN_POR_AVISAR.reconfirmacionesProximas
        .filter(
          (r) =>
            r.horasHastaReconfirmarHasta > 0 &&
            r.horasHastaReconfirmarHasta <= horas,
        )
        .map(
          ({ horasHastaPropuesta, horasHastaReconfirmarHasta, ...resto }) => ({
            ...resto,
            fechaHoraPropuesta: conFecha(horasHastaPropuesta),
            reconfirmarHasta: conFecha(horasHastaReconfirmarHasta),
          }),
        );
    return json(res, 200, { propuestasPorVencer, reconfirmacionesProximas });
  }
  // --- FRO-01:clases de diagnóstico ---
  // Como el backend real: 401 y 403 sin cuerpo; los 400 traen { error } o { errors }.
  function sinPermisoDeFacultad() {
    if (!cuenta) return (json(res, 401), true);
    if (!esAdminOFacultad(cuenta)) return (json(res, 403), true);
    return false;
  }
  const mDiag = ruta.match(/^\/api\/diagnosticos\/(\d+)$/);
  const mDiagCancelar = ruta.match(/^\/api\/diagnosticos\/(\d+)\/cancelar$/);
  const mDiagInscriptos = ruta.match(
    /^\/api\/diagnosticos\/(\d+)\/inscripciones$/,
  );
  const mAsistencia = ruta.match(
    /^\/api\/inscripciones-diagnostico\/(\d+)\/asistencia$/,
  );

  if (req.method === "GET" && ruta === "/api/diagnosticos") {
    const { clases } = estadoDiagnosticos(req, cuenta);
    // incluirTodas solo cuenta para Admin y AdminFacultad: para el resto se ignora.
    const todas =
      url.searchParams.get("incluirTodas") === "true" &&
      esAdminOFacultad(cuenta);
    const carreraId = url.searchParams.get("carreraId");
    const ahora = Date.now();
    const lista = clases
      .filter(
        (c) =>
          todas ||
          (c.estado === "Publicada" && Date.parse(c.fechaHoraInicio) > ahora),
      )
      .filter((c) => !carreraId || c.carreraId === Number(carreraId))
      .sort(
        (a, b) => Date.parse(a.fechaHoraInicio) - Date.parse(b.fechaHoraInicio),
      );
    return json(res, 200, lista);
  }

  if (req.method === "GET" && mDiag) {
    const clase = estadoDiagnosticos(req, cuenta).clases.find(
      (c) => c.id === Number(mDiag[1]),
    );
    return clase
      ? json(res, 200, clase)
      : json(res, 404, { error: "No existe la clase de diagnóstico." });
  }

  if (req.method === "POST" && ruta === "/api/diagnosticos") {
    if (sinPermisoDeFacultad()) return;
    const { clases } = estadoDiagnosticos(req, cuenta);
    const body = await leerCuerpo(req);
    const invalido = validarClase(body);
    if (invalido) return json(res, 400, invalido);
    const cupo = Number(body.cupo);
    const nueva = {
      id: Math.max(0, ...clases.map((c) => c.id)) + 1,
      carreraId: Number(body.carreraId),
      carreraNombre:
        MATERIAS.find((m) => m.carreraId === Number(body.carreraId))
          ?.carreraNombre ?? "Odontología",
      titulo: String(body.titulo).trim(),
      fechaHoraInicio: body.fechaHoraInicio,
      duracionMinutos: Number(body.duracionMinutos),
      lugar: String(body.lugar).trim(),
      indicaciones: body.indicaciones?.trim() || null,
      cupo,
      cupoLibre: cupo,
      enEspera: 0,
      inscripcionDesde: body.inscripcionDesde,
      inscripcionHasta: body.inscripcionHasta,
      estado: "Publicada",
    };
    nueva.inscripcionAbierta = estaAbierta(nueva);
    clases.push(nueva);
    return json(res, 201, nueva);
  }

  if (req.method === "PUT" && mDiag) {
    if (sinPermisoDeFacultad()) return;
    const { clases, inscripciones } = estadoDiagnosticos(req, cuenta);
    const clase = clases.find((c) => c.id === Number(mDiag[1]));
    if (!clase)
      return json(res, 404, { error: "No existe la clase de diagnóstico." });
    const body = await leerCuerpo(req);
    if (
      clase.estado !== "Publicada" ||
      Date.parse(clase.fechaHoraInicio) <= Date.now()
    ) {
      return json(res, 400, {
        error:
          "Solo se puede editar una clase publicada que todavía no empezó.",
      });
    }
    const invalido = validarClase(body);
    if (invalido) return json(res, 400, invalido);
    const lista = inscripciones[clase.id] ?? [];
    if (Number(body.carreraId) !== clase.carreraId && lista.length > 0) {
      return json(res, 400, {
        error: "No podés cambiar la carrera: la clase ya tiene inscriptos.",
      });
    }
    const ocupados = clase.cupo - clase.cupoLibre;
    const cupo = Number(body.cupo);
    if (cupo < ocupados) {
      return json(res, 400, {
        error: `No podés bajar el cupo a menos de ${ocupados}, que son los lugares ocupados.`,
      });
    }
    // Si sube el cupo, la gente en espera sube sola a Inscripta.
    const promover = Math.min(cupo - ocupados, clase.enEspera);
    lista
      .filter((i) => i.estado === "EnEspera")
      .slice(0, promover)
      .forEach((i) => (i.estado = "Inscripta"));
    const materia = MATERIAS.find(
      (m) => m.carreraId === Number(body.carreraId),
    );
    Object.assign(clase, {
      carreraId: Number(body.carreraId),
      carreraNombre: materia?.carreraNombre ?? clase.carreraNombre,
      titulo: String(body.titulo).trim(),
      fechaHoraInicio: body.fechaHoraInicio,
      duracionMinutos: Number(body.duracionMinutos),
      lugar: String(body.lugar).trim(),
      indicaciones: body.indicaciones?.trim() || null,
      cupo,
      cupoLibre: cupo - ocupados - promover,
      enEspera: clase.enEspera - promover,
      inscripcionDesde: body.inscripcionDesde,
      inscripcionHasta: body.inscripcionHasta,
    });
    clase.inscripcionAbierta = estaAbierta(clase);
    return json(res, 200, clase);
  }

  if (req.method === "POST" && mDiagCancelar) {
    if (sinPermisoDeFacultad()) return;
    const { clases, inscripciones } = estadoDiagnosticos(req, cuenta);
    const clase = clases.find((c) => c.id === Number(mDiagCancelar[1]));
    if (!clase)
      return json(res, 404, { error: "No existe la clase de diagnóstico." });
    if (clase.estado === "Cancelada")
      return json(res, 400, { error: "La clase ya está cancelada." });
    if (clase.estado === "Realizada") {
      return json(res, 400, {
        error: "No se puede cancelar una clase que ya se realizó.",
      });
    }
    clase.estado = "Cancelada";
    clase.cupoLibre = clase.cupo;
    clase.enEspera = 0;
    clase.inscripcionAbierta = false;
    (inscripciones[clase.id] ?? []).forEach((i) => (i.estado = "Cancelada"));
    return json(res, 204);
  }

  if (req.method === "GET" && mDiagInscriptos) {
    if (sinPermisoDeFacultad()) return;
    const { clases, inscripciones } = estadoDiagnosticos(req, cuenta);
    const clase = clases.find((c) => c.id === Number(mDiagInscriptos[1]));
    if (!clase)
      return json(res, 404, { error: "No existe la clase de diagnóstico." });
    return json(res, 200, inscripciones[clase.id] ?? []);
  }

  if (req.method === "POST" && mAsistencia) {
    if (sinPermisoDeFacultad()) return;
    const { clases, inscripciones } = estadoDiagnosticos(req, cuenta);
    const id = Number(mAsistencia[1]);
    const claseId = Object.keys(inscripciones).find((k) =>
      inscripciones[k].some((i) => i.id === id),
    );
    if (!claseId) return json(res, 404, { error: "No existe la inscripción." });
    const clase = clases.find((c) => c.id === Number(claseId));
    const inscripcion = inscripciones[claseId].find((i) => i.id === id);
    const body = await leerCuerpo(req);
    if (clase.estado === "Cancelada") {
      return json(res, 400, {
        error: "No se puede marcar asistencia en una clase cancelada.",
      });
    }
    if (Date.parse(clase.fechaHoraInicio) > Date.now()) {
      return json(res, 400, {
        error:
          "Solo se puede marcar la asistencia después de la hora de inicio de la clase.",
      });
    }
    // Se puede corregir (Asistio <-> Ausente) hasta que se cargue el resultado (ODO-03).
    if (!["Confirmada", "Asistio", "Ausente"].includes(inscripcion.estado)) {
      return json(res, 400, {
        error: "Solo se puede marcar la asistencia de quien confirmó.",
      });
    }
    inscripcion.estado = body.asistio ? "Asistio" : "Ausente";
    return json(res, 200, { id: inscripcion.id, estado: inscripcion.estado });
  }

  console.warn(`[mock-server] sin mapear: ${req.method} ${ruta}`);
  return json(res, 404, {
    error: `No mapeado en el mock: ${req.method} ${ruta}`,
  });
});

const PORT = Number(process.argv[2] ?? process.env.PORT ?? 3391);
server.listen(PORT, () => {
  console.log(`[mock-server] escuchando en http://localhost:${PORT}`);
});
