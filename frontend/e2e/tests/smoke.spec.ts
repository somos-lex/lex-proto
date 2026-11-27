// Pruebas de humo contra el mock-server: navegan las rutas públicas y las del
// panel con sesión demo, y verifican que carga el contenido esperado sin errores
// de consola. Corren una sola vez (en "mobile-light"): no les importa el viewport
// ni el tema, así que repetirlas en los otros 3 proyectos solo sumaría tiempo.
import { test, expect, capturarErroresDeConsola } from "../utils/fixtures";
import { loginComo } from "../utils/session";

// Alcanza con un proyecto: estas pruebas no dependen del viewport ni del tema.
test.beforeEach(async ({}, testInfo) => {
  if (testInfo.project.name !== "mobile-light") test.skip();
});

test.describe("rutas públicas", () => {
  test("home: catálogo de servicios", async ({ page }) => {
    const errores = capturarErroresDeConsola(page);
    await page.goto("/");
    await expect(page.getByRole("heading", { name: "Servicios publicados" })).toBeVisible();
    await expect(page.getByText("Diseño de identidad visual para marcas nuevas")).toBeVisible();
    expect(errores).toEqual([]);
  });

  test("detalle de servicio: proyecto cerrado", async ({ page }) => {
    const errores = capturarErroresDeConsola(page);
    await page.goto("/servicios/1");
    await expect(page.getByRole("heading", { name: "Diseño de identidad visual para marcas nuevas" })).toBeVisible();
    expect(errores).toEqual([]);
  });

  test("detalle de servicio: clase", async ({ page }) => {
    await page.goto("/servicios/2");
    await expect(page.getByRole("heading", { name: "Clases de Química orgánica para el CBC" })).toBeVisible();
  });

  test("detalle de servicio: salud", async ({ page }) => {
    await page.goto("/servicios/3");
    await expect(page.getByRole("heading", { name: "Control odontológico general" })).toBeVisible();
  });

  test("Banco de Turnos: listado", async ({ page }) => {
    const errores = capturarErroresDeConsola(page);
    await page.goto("/practicas");
    await expect(page.getByRole("heading", { level: 1, name: "Banco de Turnos" })).toBeVisible();
    await expect(page.getByRole("link", { name: "Clínica Odontológica II" })).toBeVisible();
    expect(errores).toEqual([]);
  });

  test("Banco de Turnos: detalle de un turno", async ({ page }) => {
    await page.goto("/practicas/1");
    await expect(page.getByRole("heading", { name: "Clínica Odontológica II" })).toBeVisible();
  });

  test("perfil público de un estudiante", async ({ page }) => {
    await page.goto("/estudiantes/10");
    await expect(page.getByRole("heading", { level: 1, name: "Sofía Benítez" })).toBeVisible();
  });

  test("registro: formulario visible", async ({ page }) => {
    await page.goto("/registro");
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  });

  test("login con cuenta demo redirige al panel", async ({ page }) => {
    const errores = capturarErroresDeConsola(page);
    // `?volver=` es como llega acá quien intentó entrar a una ruta protegida
    // (lo pone RequireRole): sin él, login vuelve a "/" en vez de a "/panel".
    await page.goto("/login?volver=%2Fpanel");
    await page.getByLabel(/email/i).fill("sofia@demo.com");
    await page.getByLabel(/contraseña/i).fill("Demo1234");
    await page.getByRole("button", { name: /ingresar/i }).click();
    await page.waitForURL("**/panel");
    await expect(page.getByRole("heading", { name: /^Hola/ })).toBeVisible();
    expect(errores).toEqual([]);
  });
});

test.describe("panel con sesión demo", () => {
  test("inicio del panel (sofía, estudiante y cliente)", async ({ page }) => {
    await loginComo(page, "sofia");
    const errores = capturarErroresDeConsola(page);
    await page.goto("/panel");
    await expect(page.getByRole("heading", { name: /^Hola/ })).toBeVisible();
    const hPropuestas = page.getByRole("heading", { name: "Propuestas del Banco de Turnos" });
    const hProximo = page.getByRole("heading", { name: "Próximo paso" });
    await expect(hPropuestas).toBeVisible();
    await expect(hProximo).toBeVisible();
    const boxProp = await hPropuestas.boundingBox();
    const boxProx = await hProximo.boundingBox();
    expect(boxProp && boxProx && boxProp.y < boxProx.y).toBe(true);
    expect(errores).toEqual([]);
  });

  test("mis esperas y propuestas (sofía)", async ({ page }) => {
    await page.clock.install({ time: new Date("2026-12-10T06:30:00Z") });
    await loginComo(page, "sofia");
    const errores = capturarErroresDeConsola(page);
    await page.goto("/panel/espera");

    await expect(page.getByRole("heading", { level: 1, name: "Mis esperas" })).toBeVisible();
    await expect(page.getByText("Propuesta pendiente · te toca responder")).toBeVisible();
    await expect(page.getByText("Esperando a la otra parte")).toBeVisible();
    await expect(page.getByText("Confirmado · te toca reconfirmar")).toBeVisible();
    await expect(page.getByText("Volviste a la cola conservando tu lugar.")).toBeVisible();
    await expect(page.getByText("La propuesta venció y perdiste tu lugar en la cola.")).toBeVisible();
    await expect(page.getByText("Esperando emparejamiento")).toBeVisible();

    // Aceptar propuesta 301
    await page.getByRole("button", { name: "Aceptar propuesta" }).first().click();
    await expect(page.getByText(/Confirmaste el turno/)).toBeVisible();

    // Reconfirmar propuesta 303
    await page.getByRole("button", { name: "Reconfirmar asistencia" }).first().click();
    await expect(page.getByText("Turno firme")).toBeVisible();

    // Editar franjas, renovar y cancelar entrada en cola
    await page.getByRole("button", { name: "Editar franjas" }).click();
    await expect(page.getByRole("heading", { name: "Editar franjas horarias" })).toBeVisible();
    await page.getByRole("button", { name: "Guardar franjas" }).click();
    await expect(page.getByText(/Actualizaste tus franjas/)).toBeVisible();

    await page.getByRole("button", { name: "Renovar espera" }).click();
    await expect(page.getByText(/Renovaste tu espera/)).toBeVisible();

    await page.getByRole("button", { name: "Cancelar espera" }).click();
    await expect(page.getByRole("heading", { name: /¿Cancelar tu espera/ })).toBeVisible();
    await page.getByRole("button", { name: "Sí, cancelar espera" }).click();
    await expect(page.getByText(/Saliste de la cola/)).toBeVisible();

    expect(errores).toEqual([]);
  });

  test("suspensión al anotarse en un canal (sofía)", async ({ page }) => {
    await loginComo(page, "sofia");
    const errores = capturarErroresDeConsola(page);
    await page.goto("/canales/1");
    await page.getByRole("button", { name: /Anotarme/i }).first().click();
    await page.getByRole("radio", { name: "Estudiante" }).click();
    await page.getByLabel("Lugar de atención").fill("Clínica FOUNNE __SUSPENSION__");
    await page.getByRole("button", { name: "Anotarme en la cola" }).click();
    await expect(page.getByText("Tenés una suspensión vigente en este canal.")).toBeVisible();
    await expect(page.getByText(/26\/12\/2026 14:30/)).toBeVisible();
    expect(errores.filter((e) => !e.includes("400 (Bad Request)"))).toEqual([]);
  });

  test("mis servicios (sofía)", async ({ page }) => {
    await loginComo(page, "sofia");
    await page.goto("/panel/servicios");
    await expect(page.getByRole("link", { name: "Diseño de identidad visual para marcas nuevas" })).toBeVisible();
  });

  test("trabajos recibidos (sofía, como estudiante)", async ({ page }) => {
    await loginComo(page, "sofia");
    await page.goto("/panel/trabajos?como=estudiante");
    await expect(page.getByText("Clases de Química orgánica para el CBC")).toBeVisible();
  });

  test("agenda y disponibilidad (sofía)", async ({ page }) => {
    await loginComo(page, "sofia");
    await page.goto("/panel/disponibilidad");
    await expect(page.getByRole("heading", { name: "Lunes" })).toBeVisible();
  });

  test("turnos que publico (sofía)", async ({ page }) => {
    await loginComo(page, "sofia");
    await page.goto("/panel/practicas");
    await expect(page.getByRole("link", { name: "Clínica Odontológica II" })).toBeVisible();
  });

  test("perfil y verificación (sofía)", async ({ page }) => {
    await loginComo(page, "sofia");
    await page.goto("/panel/perfil");
    await expect(page.getByText("Odontología, 4.º año")).toBeVisible();
  });

  test("inicio del panel (diego, cliente)", async ({ page }) => {
    await loginComo(page, "diego");
    const errores = capturarErroresDeConsola(page);
    await page.goto("/panel");
    await expect(page.getByRole("heading", { name: /^Hola/ })).toBeVisible();
    await expect(page.getByRole("heading", { name: "Propuestas del Banco de Turnos" })).toBeVisible();
    expect(errores).toEqual([]);
  });

  test("mis esperas (diego, cliente)", async ({ page }) => {
    await loginComo(page, "diego");
    const errores = capturarErroresDeConsola(page);
    await page.goto("/panel/espera");
    await expect(page.getByRole("heading", { level: 1, name: "Mis esperas" })).toBeVisible();
    await expect(page.getByText("Control y vacunación antirrábica").first()).toBeVisible();
    await expect(page.getByText("Rocky").first()).toBeVisible();
    expect(errores).toEqual([]);
  });

  test("contrataciones (diego, como cliente)", async ({ page }) => {
    await loginComo(page, "diego");
    await page.goto("/panel/trabajos?como=cliente");
    await expect(page.getByText("Control odontológico general")).toBeVisible();
  });

  test("personas y mascotas (diego)", async ({ page }) => {
    await loginComo(page, "diego");
    await page.goto("/panel/pacientes");
    await expect(page.getByText("Rocky")).toBeVisible();
  });

  test("mis turnos del Banco (diego)", async ({ page }) => {
    await loginComo(page, "diego");
    await page.goto("/panel/inscripciones");
    await expect(page.getByText("Clínica de Pequeños Animales")).toBeVisible();
  });
});
