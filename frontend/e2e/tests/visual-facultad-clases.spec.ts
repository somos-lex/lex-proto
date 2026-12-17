// Capturas de regresión de /panel/facultad (FRO-01): la lista de clases de
// diagnóstico, la Hoja de publicar (completa) y de editar, y el diálogo de cancelar.
// Sesión demo "facultad" inyectada por cookie (e2e/utils/session.ts), con un token propio
// por prueba: el mock le da a cada token su copia de las clases.
import { test, expect } from "../utils/fixtures";
import { loginComo } from "../utils/session";
import type { Page } from "@playwright/test";

/** La fila (tabla en escritorio, tarjeta en celular) que muestra ese texto. */
const fila = (page: Page, texto: string) =>
  page.locator("tr, li").filter({ hasText: texto }).filter({ visible: true });

test.describe("visual: panel facultad — clases de diagnóstico", () => {
  test.beforeEach(async ({ page }, testInfo) => {
    await loginComo(
      page,
      "facultad",
      undefined,
      `visual-${testInfo.project.name}-${testInfo.workerIndex}-${Date.now()}`
    );
  });

  test("listado", async ({ page }) => {
    await page.goto("/panel/facultad");
    await expect(
      page.getByRole("heading", { level: 1, name: "Clases de diagnóstico" })
    ).toBeVisible();
    await expect(
      page
        .getByText("Diagnóstico de cirugía bucal", { exact: true })
        .filter({ visible: true })
    ).toBeVisible();
    await expect(page).toHaveScreenshot("facultad-clases-listado.png", {
      fullPage: true,
    });
  });

  test("hoja: publicar una clase", async ({ page }) => {
    await page.goto("/panel/facultad");
    await page.getByRole("button", { name: "Publicar clase" }).click();
    const hoja = page.getByRole("dialog");
    await expect(hoja.getByLabel("Carrera", { exact: true })).toBeVisible();
    await hoja
      .getByLabel("Carrera", { exact: true })
      .selectOption({ label: "Odontología" });
    await hoja.getByLabel("Título").fill("Clase de diagnóstico de la cátedra");
    await hoja.getByLabel("Fecha de la clase").fill("2099-07-15");
    await hoja.getByLabel("Hora de inicio").fill("09:00");
    await hoja.getByLabel("Lugar").fill("Facultad de Odontología, Planta baja");
    await hoja
      .getByLabel("Indicaciones (opcional)")
      .fill("Traé tu DNI y estudios previos, si los tenés.");
    await hoja.getByLabel("Cupo", { exact: true }).fill("20");
    await hoja.getByLabel("Inscripción desde (fecha)").fill("2099-06-01");
    await hoja.getByLabel("Inscripción desde (hora)").fill("00:00");
    await hoja.getByLabel("Inscripción hasta (fecha)").fill("2099-07-13");
    await hoja.getByLabel("Inscripción hasta (hora)").fill("23:59");
    // Sin fullPage: la Hoja es un overlay fijo (el fondo queda inerte).
    await expect(page).toHaveScreenshot("facultad-clases-hoja-publicar.png");

    await hoja.getByRole("button", { name: "Publicar clase" }).click();
    await expect(
      page.getByText(
        'Se publicó la clase "Clase de diagnóstico de la cátedra".'
      )
    ).toBeVisible();
    await expect(
      page
        .getByText("Clase de diagnóstico de la cátedra", { exact: true })
        .filter({ visible: true })
    ).toBeVisible();
  });

  test("hoja: editar una clase", async ({ page }) => {
    await page.goto("/panel/facultad");
    await fila(page, "18 de 30 lugares ocupados")
      .getByRole("button", { name: "Editar" })
      .click();
    const hoja = page.getByRole("dialog");
    await expect(
      hoja.getByRole("heading", { name: "Editar la clase" })
    ).toBeVisible();
    await expect(hoja.getByLabel("Hora de inicio")).toHaveValue("09:00");
    await expect(page).toHaveScreenshot("facultad-clases-hoja-editar.png");
  });

  test("diálogo: confirmar cancelar", async ({ page }) => {
    await page.goto("/panel/facultad");
    await fila(page, "Diagnóstico de cirugía bucal")
      .getByRole("button", { name: "Cancelar" })
      .click();
    await expect(
      page.getByRole("dialog").getByText(/no se genera ninguna sanción/)
    ).toBeVisible();
    await expect(page).toHaveScreenshot("facultad-clases-dialogo-cancelar.png");
  });
});
