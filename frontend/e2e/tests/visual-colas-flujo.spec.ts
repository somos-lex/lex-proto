// Recorrido de punta a punta de una cola del Banco de Turnos (ticket 11):
// anotarse en un canal, ver la propuesta en "Mis esperas", aceptarla y llegar
// a la reconfirmación. Corre en los 4 proyectos (390/1440 × claro/oscuro, ver
// playwright.config.ts) contra el mock-server, con una hora fija para que los
// plazos y la antigüedad no se desincronicen con el tiempo real.
//
// Las fixtures son estáticas (ver e2e/README.md: "por qué un mock-server"), así
// que el emparejamiento 301 que aparece en /panel/espera no nace realmente de
// la anotación hecha en el paso anterior: son dos pasos del mismo guion, como
// el resto de las pruebas de este módulo (ver smoke.spec.ts).
import { test, expect } from "../utils/fixtures";
import { loginComo } from "../utils/session";

const AHORA = new Date("2026-12-10T06:30:00Z");

test.describe("visual: colas - flujo de anotación a reconfirmación (sofía)", () => {
  test("anotarse en un canal, ver la propuesta, aceptar y llegar a la reconfirmación", async ({ page }) => {
    await page.clock.install({ time: AHORA });
    await loginComo(page, "sofia");

    // 1. Anotarse en el canal 1 ("Operatoria dental — caries simples") como estudiante.
    await page.goto("/canales/1");
    await expect(page.getByRole("heading", { level: 1, name: "Operatoria dental — caries simples" })).toBeVisible();
    await page.getByRole("button", { name: /Anotarme/i }).first().click();
    await page.getByRole("radio", { name: "Estudiante" }).click();
    await page.getByLabel("Lugar de atención").fill("Clínica de la FOUNNE, Av. Libertad 5450, box 12 (E2E)");
    await page.getByRole("button", { name: "Anotarme en la cola" }).click();
    // ConfirmacionEntrada se renderiza dos veces (versión mobile y versión de
    // escritorio: ver CanalAnotacionPanel.tsx), una de las dos oculta con
    // `display: none` según el viewport. `getByText` no filtra por eso, pero
    // `getByRole` sí: un elemento con `display: none` no entra al árbol de
    // accesibilidad, así que acotar por el role="status" del Aviso alcanza.
    await expect(page.getByRole("status").filter({ hasText: "Ya estás en la cola." })).toBeVisible();
    await expect(page).toHaveScreenshot("colas-flujo-1-anotado.png", { fullPage: true });

    // 2. Ver la propuesta en "Mis esperas" (emparejamiento 301, fixture de sofía).
    await page.goto("/panel/espera");
    await expect(page.getByRole("heading", { level: 1, name: "Mis esperas" })).toBeVisible();
    await expect(page.getByText("Propuesta pendiente · te toca responder")).toBeVisible();
    await expect(page).toHaveScreenshot("colas-flujo-2-propuesta.png", { fullPage: true });

    // 3. Aceptar: como la otra parte ya había aceptado (fixture), el emparejamiento
    // pasa a Confirmado y queda a la espera de la reconfirmación. Es la única
    // tarjeta con este botón (la otra propuesta pendiente de sofía ya la aceptó).
    await page.getByRole("button", { name: "Aceptar propuesta" }).click();
    await expect(page.getByText(/Confirmaste el turno/)).toBeVisible();
    await expect(page.getByText("Confirmado · te toca reconfirmar").first()).toBeVisible();
    await expect(page).toHaveScreenshot("colas-flujo-3-confirmado.png", { fullPage: true });

    // 4. Reconfirmar: hay dos turnos confirmados esperando reconfirmación (el que
    // recién se aceptó y uno preexistente de la fixture); con `.first()` se llega
    // igual al punto pedido por el ticket, el ciclo de reconfirmación completo.
    await page.getByRole("button", { name: "Reconfirmar asistencia" }).first().click();
    await expect(page.getByText(/Reconfirmaste tu asistencia/)).toBeVisible();
    await expect(page.getByText("Turno firme").first()).toBeVisible();
    await expect(page).toHaveScreenshot("colas-flujo-4-reconfirmado.png", { fullPage: true });
  });
});
