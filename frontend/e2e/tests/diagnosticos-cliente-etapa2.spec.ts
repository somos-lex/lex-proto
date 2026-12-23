import { test, expect, capturarErroresDeConsola } from "../utils/fixtures";
import { loginComo } from "../utils/session";

// Igual que smoke: no depende de tema/viewport; corre una vez en mobile-light.
test.beforeEach(async ({}, testInfo) => {
  if (testInfo.project.name !== "mobile-light") test.skip();
});

test.describe("FRO-02 Etapa 2: mis diagnósticos (cliente)", () => {
  test("nav cliente muestra Mis diagnósticos", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa2-nav");
    await page.goto("/panel");

    const menu = page.getByRole("button", { name: /men[úu]/i }).first();
    await expect(menu).toBeVisible({ timeout: 10000 });
    await menu.click();

    await expect(
      page.getByRole("link", { name: "Mis diagnósticos", exact: true }).locator("visible=true").first(),
    ).toBeVisible({ timeout: 10000 });
  });

  test("listado muestra próximos/pasados, estados, motivos y cuenta regresiva", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa2-listado");
    const errores = capturarErroresDeConsola(page);
    await page.goto("/panel/diagnosticos");

    await expect(page.getByRole("heading", { name: "Mis diagnósticos", level: 1 })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Próximos" })).toBeVisible();
    await expect(page.getByRole("heading", { name: /Anteriores|Historial/ })).toBeVisible();

    await expect(page.getByText("Anotado").first()).toBeVisible();
    await expect(page.getByText("En lista de espera, lugar 1")).toBeVisible();
    await expect(page.getByText("Confirmaste tu asistencia").first()).toBeVisible();
    await expect(page.getByText("Asististe")).toBeVisible();
    await expect(page.getByText("Faltó")).toBeVisible();
    await expect(page.getByText("Cancelada").first()).toBeVisible();

    await expect(page.getByText("Cancelaste esta inscripción.")).toBeVisible();
    await expect(page.getByText("La inscripción se canceló porque no se confirmó a tiempo.")).toBeVisible();
    await expect(page.getByText(/Te quedan .*para confirmar/)).toBeVisible();
    await expect(page.getByText("Vas a poder confirmar la asistencia más cerca de la fecha de la clase.")).toBeVisible();
    await expect(page.getByText("Si se libera un lugar, tu inscripción se actualiza automáticamente.")).toBeVisible();

    expect(errores).toEqual([]);
  });

  test("confirmar asistencia actualiza la inscripción", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa2-confirmar");
    await page.goto("/panel/diagnosticos");

    const botonConfirmar = page.getByRole("button", { name: "Confirmar asistencia", exact: true });
    await expect(botonConfirmar).toBeVisible({ timeout: 10000 });
    await expect(botonConfirmar).toHaveCount(1); // solo la inscripción en ventana
    await botonConfirmar.click();

    await expect(page.getByText("Confirmaste tu asistencia.").first()).toBeVisible({ timeout: 10000 });
    await expect(page.getByRole("button", { name: "Confirmar asistencia", exact: true })).toHaveCount(0);
  });

  test("en lista de espera no muestra confirmar y explica el estado", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa2-espera");
    await page.goto("/panel/diagnosticos");

    const cardEspera = page.getByRole("listitem").filter({ hasText: "En lista de espera, lugar 1" });
    await expect(cardEspera).toBeVisible();
    await expect(cardEspera.getByRole("button", { name: "Confirmar asistencia" })).toHaveCount(0);
    await expect(cardEspera.getByText("Si se libera un lugar, tu inscripción se actualiza automáticamente.")).toBeVisible();
  });

  test("inscripción antes de la ventana no permite confirmar todavía", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa2-antes-ventana");
    await page.goto("/panel/diagnosticos");

    const cardAntes = page
      .getByRole("listitem")
      .filter({ hasText: "Vas a poder confirmar la asistencia más cerca de la fecha de la clase." });
    await expect(cardAntes).toBeVisible();
    await expect(cardAntes.getByRole("button", { name: "Confirmar asistencia" })).toHaveCount(0);
    await expect(cardAntes.getByText("Anotado")).toBeVisible();
  });

  test("cancelar inscripción la marca cancelada y promueve la espera", async ({ page }) => {
    await loginComo(page, "diego", undefined, "diag-etapa2-cancelar");
    await page.goto("/panel/diagnosticos");

    const cardConfirmada = page.getByRole("listitem").filter({ hasText: "Confirmaste tu asistencia" }).first();
    await expect(cardConfirmada).toBeVisible();
    await cardConfirmada.getByRole("button", { name: "Cancelar inscripción", exact: true }).click();

    const dialogo = page.getByRole("dialog");
    await expect(dialogo).toBeVisible();
    await expect(dialogo.getByRole("heading", { name: "Cancelar inscripción" })).toBeVisible();
    await dialogo.getByRole("button", { name: "Sí, cancelar inscripción", exact: true }).click();

    await expect(page.getByText("La inscripción fue cancelada.")).toBeVisible({ timeout: 10000 });
    // La espera (103) se promueve server-side; el listado se refresca.
    await expect(page.getByText("En lista de espera, lugar 1")).toHaveCount(0, { timeout: 10000 });
    await expect(page.getByText("Cancelaste esta inscripción.").first()).toBeVisible();
  });

  test("cliente sin inscripciones ve estado vacío", async ({ page }) => {
    await loginComo(page, "sofia", undefined, "diag-etapa2-vacio");
    await page.goto("/panel/diagnosticos");

    await expect(page.getByText("Todavía no tenés diagnósticos")).toBeVisible();
    await expect(page.getByRole("link", { name: "Ver clases de diagnóstico" })).toBeVisible();
  });
});