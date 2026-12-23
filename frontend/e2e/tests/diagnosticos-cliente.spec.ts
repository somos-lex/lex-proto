import { test, expect, capturarErroresDeConsola } from "../utils/fixtures";
import { loginComo } from "../utils/session";

// Igual que smoke: no depende de tema/viewport; corre una vez en mobile-light.
test.beforeEach(async ({}, testInfo) => {
  if (testInfo.project.name !== "mobile-light") test.skip();
});

async function abrirPanelInscripcion(page: import("@playwright/test").Page) {
  const dialog = page.getByRole("dialog");
  const selectVisible = dialog.getByLabel("Paciente (persona)");
  if (await selectVisible.isVisible().catch(() => false)) return dialog;

  // Mobile: abrir la hoja asomada (botón visible fuera del dialog).
  const abrir = page
    .getByRole("button", { name: "Anotar a un paciente", exact: true })
    .locator("visible=true")
    .first();
  await expect(abrir).toBeVisible({ timeout: 10000 });
  await abrir.click();

  await expect(dialog).toBeVisible({ timeout: 10000 });
  return dialog;
}

async function selectPacienteVisible(dialog: import("@playwright/test").Locator) {
  // Esperar a que carguen los pacientes (el select aparece cuando hay humanos).
  const select = dialog.getByLabel("Paciente (persona)");
  await expect(select).toBeVisible({ timeout: 15000 });
  return select;
}

async function enviarInscripcion(dialog: import("@playwright/test").Locator) {
  await dialog.getByRole("button", { name: "Anotar a un paciente", exact: true }).click();
}

test.describe("FRO-02 Etapa 1: diagnósticos (cliente)", () => {
  test("listado público muestra clases publicadas/futuras, apertura y sin datos personales", async ({ page }) => {
    const errores = capturarErroresDeConsola(page);
    await page.goto("/diagnosticos");

    await expect(page.getByRole("heading", { name: "Diagnósticos", level: 1 })).toBeVisible();
    await expect(page.getByRole("link", { name: /Diagnóstico de cirugía bucal/i })).toBeVisible();
    await expect(page.getByText("Abierta").first()).toBeVisible();
    await expect(page.getByText(/Abre el/i).first()).toBeVisible();
    await expect(page.getByText("Juan Pérez")).toHaveCount(0);
    await expect(page.getByText("30123456")).toHaveCount(0);
    await expect(page.locator('a[href="/diagnosticos/4"]')).toHaveCount(0);
    await expect(page.locator('a[href="/diagnosticos/3"]')).toHaveCount(0);
    expect(errores).toEqual([]);
  });

  test("nav pública muestra Diagnósticos", async ({ page }) => {
    await page.goto("/");
    // En mobile la nav pública está dentro del menú (drawer).
    const menu = page.getByRole("button", { name: /men[úu]/i }).first();
    await expect(menu).toBeVisible({ timeout: 10000 });
    await menu.click();
    await expect(page.getByRole("link", { name: "Diagnósticos", exact: true }).locator("visible=true").first()).toBeVisible({ timeout: 10000 });
  });

  test("detalle muestra datos y CTA; clase cancelada visible por URL directa", async ({ page }) => {
    await page.goto("/diagnosticos/1");
    await expect(page.getByRole("heading", { name: "Clase de diagnóstico", level: 1 })).toBeVisible();
    await expect(page.getByText("Traé tu DNI y estudios previos, si los tenés.")).toBeVisible();
    await expect(page.getByText(/lugares libres/i).first()).toBeVisible();
    await expect(page.getByRole("heading", { name: "Cómo funciona" })).toBeVisible();

    await page.goto("/diagnosticos/4");
    await expect(page.getByRole("heading", { name: "Clase de diagnóstico", level: 1 })).toBeVisible();
    await expect(page.getByText("Esta clase no está recibiendo inscripciones.")).toBeVisible();
  });

  test("cliente puede inscribirse (humano) y ve resultado Anotado", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa1-ok");
    const errores = capturarErroresDeConsola(page);
    await page.goto("/diagnosticos/1");

    const dialog = await abrirPanelInscripcion(page);
    const select = await selectPacienteVisible(dialog);
    await select.selectOption({ label: "Diego Ramírez" });
    await enviarInscripcion(dialog);

    await expect(dialog.getByText("Anotado")).toBeVisible({ timeout: 10000 });
    expect(errores).toEqual([]);
  });

  test("cuando no hay cupo queda en lista de espera", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa1-espera");
    await page.goto("/diagnosticos/2");

    const dialog = await abrirPanelInscripcion(page);
    const select = await selectPacienteVisible(dialog);
    await select.selectOption({ label: "Diego Ramírez" });
    await enviarInscripcion(dialog);

    await expect(dialog.getByText(/En lista de espera/i)).toBeVisible({ timeout: 10000 });
  });

  test("selector no muestra animales", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa1-humano");
    await page.goto("/diagnosticos/1");
    const dialog = await abrirPanelInscripcion(page);
    const select = await selectPacienteVisible(dialog);
    await expect(select.getByRole("option", { name: "Diego Ramírez" })).toHaveCount(1);
    await expect(select.getByRole("option", { name: /Rocky/i })).toHaveCount(0);
  });

  test("cliente sin personas ve acceso a pacientes", async ({ page }) => {
    await loginComo(page, "sofia", undefined, "diag-etapa1-sin-pacientes");
    await page.goto("/diagnosticos/1");
    const dialog = await abrirPanelInscripcion(page);
    await expect(dialog.getByText("Todavía no cargaste una persona.")).toBeVisible({ timeout: 15000 });
    await expect(dialog.getByRole("link", { name: "Ir a Personas y mascotas" })).toBeVisible();
  });

  test("errores del backend se muestran tal cual", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa1-duplicado");
    await page.goto("/diagnosticos/1");
    let dialog = await abrirPanelInscripcion(page);
    let select = await selectPacienteVisible(dialog);
    await select.selectOption({ label: "Diego Ramírez" });
    await enviarInscripcion(dialog);
    await expect(dialog.getByText("Anotado")).toBeVisible({ timeout: 10000 });

    await page.goto("/diagnosticos/2");
    dialog = await abrirPanelInscripcion(page);
    select = await selectPacienteVisible(dialog);
    await select.selectOption({ label: "Diego Ramírez" });
    await enviarInscripcion(dialog);
    await expect(
      dialog.getByText("Este paciente ya está anotado en otra clase de diagnóstico."),
    ).toBeVisible({ timeout: 10000 });
  });
});
