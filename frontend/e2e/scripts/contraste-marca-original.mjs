// Verificación de contraste (WCAG 2.x) de los tokens de "marca original"
// (manual de identidad: Azul Profundo, Acento Lima, Blanco Roto, Gris Oscuro).
// Lee los valores directamente de app/globals.css para que la tabla nunca se
// desincronice del CSS real. Uso: node e2e/scripts/contraste-marca-original.mjs [--md]
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import path from "node:path";

const AQUI = path.dirname(fileURLToPath(import.meta.url));
const CSS = readFileSync(path.join(AQUI, "..", "..", "app", "globals.css"), "utf8");

function leerTokens(bloque) {
  const tokens = {};
  const re = /--color-([a-z0-9-]+):\s*([^;]+);/g;
  let m;
  while ((m = re.exec(bloque))) tokens[m[1]] = m[2].trim();
  return tokens;
}

// Bloque claro: el primer @theme { ... }. Bloque oscuro: el selector
// [data-theme="dark"] { ... } (no el de @custom-variant, que solo lo menciona).
const inicioOscuro = CSS.search(/\[data-theme="dark"\]\s*\{/);
const claro = leerTokens(CSS.slice(0, inicioOscuro));
const oscuroBloque = CSS.slice(inicioOscuro, inicioOscuro + 3000);
const oscuro = { ...claro, ...leerTokens(oscuroBloque) };

function hexToRgb(h) {
  h = h.replace("#", "");
  return [0, 2, 4].map((i) => parseInt(h.slice(i, i + 2), 16) / 255);
}
const lin = (c) => (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4);
function lum(h) {
  const [r, g, b] = hexToRgb(h).map(lin);
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}
function contrast(a, b) {
  const [x, y] = [lum(a), lum(b)].sort((p, q) => q - p);
  return (x + 0.05) / (y + 0.05);
}

// [frente, fondo, uso, mínimo]
const PARES = [
  ["ink", "canvas", "Texto principal sobre el fondo", 4.5],
  ["ink", "surface", "Texto principal sobre superficie", 4.5],
  ["ink-2", "canvas", "Secundario sobre el fondo", 4.5],
  ["ink-2", "surface", "Secundario sobre superficie", 4.5],
  ["ink-2", "surface-2", "Secundario sobre hundido", 4.5],
  ["ink-3", "surface", "Ayudas y placeholder", 4.5],
  ["ink-3", "canvas", "Ayudas sobre el fondo", 4.5],
  ["on-accent", "accent", "Botón primario (CTA lima)", 4.5],
  ["on-accent", "accent-hover", "Botón primario en hover", 4.5],
  ["on-accent-soft", "accent-soft", "\"Te toca\", \"Sin costo\", ítem activo", 4.5],
  ["link", "canvas", "Links sobre el fondo", 4.5],
  ["link", "surface", "Links y botón fantasma sobre superficie", 4.5],
  ["link", "surface-2", "Link sobre hundido", 4.5],
  ["link", "accent-soft", "Link sobre el chip suave", 4.5],
  ["on-cred", "cred", "Texto del carnet (blanco sobre azul profundo)", 4.5],
  ["focus", "canvas", "Anillo de foco sobre el fondo (1.4.11)", 3],
  ["focus", "surface", "Anillo de foco sobre superficie (1.4.11)", 3],
  ["on-ok", "ok", "Tilde del sello y del nodo \"ok\" sobre lima", 4.5],
  ["ok-ink", "ok-soft", "Chip Completado, aviso de éxito", 4.5],
  ["warn-ink", "warn-soft", "Aviso de advertencia", 4.5],
  ["danger-ink", "danger-soft", "Aviso de error, chip Disputa", 4.5],
  ["danger", "surface", "Error de campo", 4.5],
  ["info-ink", "info-soft", "Aviso informativo", 4.5],
  ["star", "surface", "Estrella de la calificación (gráfico)", 3],
  ["v-proyecto", "v-proyecto-soft", "Portada de Proyecto cerrado", 4.5],
  ["v-clases", "v-clases-soft", "Portada de Clases", 4.5],
  ["v-salud", "v-salud-soft", "Portada de Salud", 4.5],
  ["line-strong", "surface", "Borde de inputs (1.4.11)", 3],
  ["canvas", "inverse", "Texto del toast y del botón fuerte", 4.5],
  ["inverse-link", "inverse", "Link del toast", 4.5],
  ["inverse-ok", "inverse", "Ícono de éxito del toast", 3],
  // Caso conocido, sin requisito automático: el lima como relleno "vacío" (sin
  // texto ni tilde encima) no llega a 3:1 sobre blanco. Por eso el nodo
  // "actual" del Riel y la barra de PagoProgreso llevan un filete en `brand`
  // que les da el borde que el color solo no garantiza (ver componentes).
  ["accent", "surface", "Lima como relleno sin texto (gráfico; requiere filete)", 0],
];

function tabla(tokens) {
  return PARES.map(([f, b, uso, min]) => {
    const r = contrast(tokens[f], tokens[b]);
    return { f, b, uso, min, r, ok: r >= min, hf: tokens[f], hb: tokens[b] };
  });
}

const filasClaro = tabla(claro);
const filasOscuro = tabla(oscuro);
const md = process.argv.includes("--md");

if (md) {
  console.log("| Par | Uso | Claro | Ratio | Oscuro | Ratio | Mínimo |");
  console.log("| --- | --- | --- | --- | --- | --- | --- |");
  for (let i = 0; i < filasClaro.length; i++) {
    const c = filasClaro[i], o = filasOscuro[i];
    console.log(
      `| \`${c.f}\` sobre \`${c.b}\` | ${c.uso} | \`${c.hf} / ${c.hb}\` | **${c.r.toFixed(2)}** | \`${o.hf} / ${o.hb}\` | **${o.r.toFixed(2)}** | ${c.min ? c.min + ":1 " + (c.ok && o.ok ? "✓" : "✗") : "— (ver nota)"} |`,
    );
  }
} else {
  let fallas = 0;
  for (const [modo, filas] of [["claro", filasClaro], ["oscuro", filasOscuro]]) {
    console.log(`\n--- ${modo} ---`);
    for (const r of filas) {
      if (r.min && !r.ok) fallas++;
      console.log(
        `${r.min === 0 ? "·· " : r.ok ? "ok " : "XX "} ${r.f.padEnd(16)} / ${r.b.padEnd(10)} ${r.r.toFixed(2).padStart(6)} (min ${r.min || "—"})  ${r.hf} / ${r.hb}`,
      );
    }
  }
  console.log(fallas ? `\nHAY ${fallas} FALLAS` : "\ntodo pasa AA (el par sin mínimo es el caso documentado arriba)");
  process.exitCode = fallas ? 1 : 0;
}
