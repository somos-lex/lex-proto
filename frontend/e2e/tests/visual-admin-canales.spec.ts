// Capturas de regresión de /panel/admin/canales (ticket 12, Parte B): el listado
// con inactivos, la Hoja de alta y de edición (materia bloqueada) y el diálogo de
// confirmar Desactivar. Sesión demo "admin" inyectada por cookie (e2e/utils/session.ts).
import { test, expect } from "../utils/fixtures";
import { loginComo } from "../utils/session";

test.describe("visual: panel admin — canales", () => {
  test.beforeEach(async ({ page }) => {
    await loginComo(page, "admin");
  });

  test("listado", async ({ page }) => {
    await page.goto("/panel/admin/canales");
    await expect(page.getByRole("heading", { level: 1, name: "Canales del Banco de Turnos" })).toBeVisible();
    await expect(page.getByText("Endodoncia — tratamiento de conducto")).toBeVisible();
    await expect(page).toHaveScreenshot("admin-canales-listado.png", { fullPage: true });
  });

  test("hoja: nuevo canal", async ({ page }) => {
    await page.goto("/panel/admin/canales");
    await page.getByRole("button", { name: "Nuevo canal" }).click();
    await expect(page.getByRole("dialog").getByRole("heading", { name: "Nuevo canal" })).toBeVisible();
    // Sin fullPage: la Hoja es un overlay fijo (el fondo queda inerte y sin scroll),
    // y una captura de página completa repite el fondo detrás sin el velo oscurecido.
    await expect(page).toHaveScreenshot("admin-canales-hoja-nuevo.png");
  });

  test("hoja: editar canal (materia bloqueada)", async ({ page }) => {
    await page.goto("/panel/admin/canales");
    await page
      .getByRole("listitem")
      .filter({ hasText: "Operatoria dental — caries simples" })
      .getByRole("button", { name: "Editar" })
      .click();
    const hoja = page.getByRole("dialog");
    await expect(hoja.getByRole("heading", { name: /^Editar/ })).toBeVisible();
    await expect(hoja.getByLabel("Materia")).toBeDisabled();
    await expect(page).toHaveScreenshot("admin-canales-hoja-editar.png");
  });

  test("diálogo: confirmar desactivar", async ({ page }) => {
    await page.goto("/panel/admin/canales");
    await page
      .getByRole("listitem")
      .filter({ hasText: "Operatoria dental — caries simples" })
      .getByRole("button", { name: "Desactivar" })
      .click();
    await expect(page.getByRole("dialog").getByText(/no admite anotaciones nuevas/)).toBeVisible();
    await expect(page).toHaveScreenshot("admin-canales-dialogo-desactivar.png");
  });
});
