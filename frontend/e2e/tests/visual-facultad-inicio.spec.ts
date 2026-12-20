// Capturas de la home de AdminFacultad (FRO-01): resumen, próximo encuentro y accesos.
import { test, expect } from "../utils/fixtures";
import { loginComo } from "../utils/session";

test.describe("visual: panel facultad — inicio", () => {
  test.beforeEach(async ({ page }, testInfo) => {
    await loginComo(
      page,
      "facultad",
      undefined,
      `visual-inicio-${testInfo.project.name}-${testInfo.workerIndex}-${Date.now()}`,
    );
  });

   test("home del panel de facultad", async ({ page }) => {
    await page.goto("/panel");
    await expect(page.getByRole("heading", { level: 1, name: "Panel de Facultad" })).toBeVisible();
    // Esperar a que terminen de cargar los datos: "Clases recientes" solo existe
    // cuando se dejó de mostrar el esqueleto de carga.
    await expect(page.getByRole("heading", { level: 2, name: "Clases recientes" })).toBeVisible();
    await expect(page).toHaveScreenshot("facultad-inicio.png", { fullPage: true });
  });
});