// Capturas de regresión de /panel/facultad/[id] (FRO-01): los inscriptos de una clase realizada
// (con los botones de asistencia) y de una clase futura (sin ellos, con el aviso).
import { test, expect } from "../utils/fixtures";
import { loginComo } from "../utils/session";

test.describe("visual: panel facultad — inscriptos y asistencia", () => {
  test.beforeEach(async ({ page }, testInfo) => {
    await loginComo(
      page,
      "facultad",
      undefined,
      `visual-ins-${testInfo.project.name}-${testInfo.workerIndex}-${Date.now()}`,
    );
  });

  test("clase realizada: con asistencia", async ({ page }) => {
    await page.goto("/panel/facultad/3");
    await expect(page.getByText("Luis Acosta", { exact: true }).filter({ visible: true })).toBeVisible();
    await expect(page).toHaveScreenshot("facultad-inscriptos-realizada.png", { fullPage: true });
  });

  test("clase futura: sin asistencia", async ({ page }) => {
    await page.goto("/panel/facultad/1");
    await expect(page.getByText("Marta Gómez", { exact: true }).filter({ visible: true })).toBeVisible();
    await expect(page).toHaveScreenshot("facultad-inscriptos-futura.png", { fullPage: true });
  });
});