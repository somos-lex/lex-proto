// Pruebas de humo contra el mock-server: navegan las rutas públicas y las del
// panel con sesión demo, y verifican que carga el contenido esperado sin errores
// de consola. Corren una sola vez (en "mobile-light"): no les importa el viewport
// ni el tema, así que repetirlas en los otros 3 proyectos solo sumaría tiempo.
import { test, expect, capturarErroresDeConsola } from "../utils/fixtures";
import { loginComo, tokenDe } from "../utils/session";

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

// Admin 12B (/panel/admin/canales): bloque propio, bandeja de canales del Banco.
test.describe("panel admin: canales (admin)", () => {
  test.beforeEach(async ({}, testInfo) => {
    if (testInfo.project.name !== "mobile-light") test.skip();
  });

  test("listado con inactivos, alta, edición con materia bloqueada y activar/desactivar", async ({ page }) => {
    // Token propio: las altas y los cambios de esta prueba no tocan la lista que ven las demás.
    await loginComo(page, "admin", undefined, `canales-${Date.now()}`);
    const errores = capturarErroresDeConsola(page);
    await page.goto("/panel/admin/canales");
    await expect(page.getByRole("heading", { level: 1, name: "Canales del Banco de Turnos" })).toBeVisible();

    // Con incluirInactivos=true y sesión de Admin también se ven los desactivados.
    const filaEndodoncia = page.getByRole("listitem").filter({ hasText: "Endodoncia — tratamiento de conducto" });
    await expect(filaEndodoncia).toBeVisible();
    await expect(filaEndodoncia.getByText("Inactivo")).toBeVisible();

    // Alta: nombre repetido en la misma materia -> error del backend.
    await page.getByRole("button", { name: "Nuevo canal" }).click();
    const hoja = page.getByRole("dialog");
    await expect(hoja.getByRole("heading", { name: "Nuevo canal" })).toBeVisible();
    await hoja.getByRole("combobox", { name: "Materia", exact: true }).selectOption({ label: "Clínica Odontológica II · Odontología" });
    await hoja.getByLabel("Nombre del canal").fill("Operatoria dental — caries simples");
    await hoja.getByRole("button", { name: "Crear canal" }).click();
    await expect(hoja.getByText(/Ya existe un canal 'Operatoria dental/)).toBeVisible();

    // Con un nombre libre, se crea.
    await hoja.getByLabel("Nombre del canal").fill("Prótesis removible — reposición");
    await hoja.getByRole("button", { name: "Crear canal" }).click();
    await expect(page.getByText('Se creó el canal "Prótesis removible — reposición".')).toBeVisible();

    // Edición: la materia queda bloqueada.
    const filaVeterinaria = page.getByRole("listitem").filter({ hasText: "Control y vacunación antirrábica" });
    await filaVeterinaria.getByRole("button", { name: "Editar" }).click();
    const hojaEditar = page.getByRole("dialog");
    await expect(hojaEditar.getByLabel("Materia")).toBeDisabled();
    await hojaEditar.getByRole("button", { name: "Cancelar" }).click();

    // Desactivar pide confirmación explicando qué pasa con las colas ya en curso.
    const filaOperatoria = page.getByRole("listitem").filter({ hasText: "Operatoria dental — caries simples" });
    await filaOperatoria.getByRole("button", { name: "Desactivar" }).click();
    const dialogoDesactivar = page.getByRole("dialog");
    await expect(dialogoDesactivar.getByText(/no admite anotaciones nuevas/)).toBeVisible();
    await dialogoDesactivar.getByRole("button", { name: "Desactivar canal" }).click();
    await expect(page.getByText('Se desactivó el canal "Operatoria dental — caries simples".')).toBeVisible();

    // Se reactiva sin confirmación.
    await page
      .getByRole("listitem")
      .filter({ hasText: "Operatoria dental — caries simples" })
      .getByRole("button", { name: "Activar" })
      .click();
    await expect(page.getByText('Se activó el canal "Operatoria dental — caries simples".')).toBeVisible();

    // El 400 del nombre repetido es a propósito: el navegador lo registra en la consola.
    expect(errores.filter((e) => !e.includes("status of 400"))).toEqual([]);
  });
});

// AdminFacultad 12B (/panel/admin/canales): bloque propio, bandeja de canales del Banco.
test.describe("panel admin: canales (facultad)", () => {
  test.beforeEach(async ({}, testInfo) => {
    if (testInfo.project.name !== "mobile-light") test.skip();
  });

  test("listado con inactivos, alta, edición con materia bloqueada y activar/desactivar", async ({ page }) => {
    // Token propio: las altas y los cambios de esta prueba no tocan la lista que ven las demás.
    await loginComo(page, "facultad", undefined, `canales-${Date.now()}`);
    const errores = capturarErroresDeConsola(page);
    await page.goto("/panel/admin/canales");
    await expect(page.getByRole("heading", { level: 1, name: "Canales del Banco de Turnos" })).toBeVisible();

    // Con incluirInactivos=true y sesión de facultad también se ven los desactivados.
    const filaEndodoncia = page.getByRole("listitem").filter({ hasText: "Endodoncia — tratamiento de conducto" });
    await expect(filaEndodoncia).toBeVisible();
    await expect(filaEndodoncia.getByText("Inactivo")).toBeVisible();

    // Alta: nombre repetido en la misma materia -> error del backend.
    await page.getByRole("button", { name: "Nuevo canal" }).click();
    const hoja = page.getByRole("dialog");
    await expect(hoja.getByRole("heading", { name: "Nuevo canal" })).toBeVisible();
    await hoja.getByRole("combobox", { name: "Materia", exact: true }).selectOption({ label: "Clínica Odontológica II · Odontología" });
    await hoja.getByLabel("Nombre del canal").fill("Operatoria dental — caries simples");
    await hoja.getByRole("button", { name: "Crear canal" }).click();
    await expect(hoja.getByText(/Ya existe un canal 'Operatoria dental/)).toBeVisible();

    // Con un nombre libre, se crea.
    await hoja.getByLabel("Nombre del canal").fill("Prótesis removible — reposición");
    await hoja.getByRole("button", { name: "Crear canal" }).click();
    await expect(page.getByText('Se creó el canal "Prótesis removible — reposición".')).toBeVisible();

    // Edición: la materia queda bloqueada.
    const filaVeterinaria = page.getByRole("listitem").filter({ hasText: "Control y vacunación antirrábica" });
    await filaVeterinaria.getByRole("button", { name: "Editar" }).click();
    const hojaEditar = page.getByRole("dialog");
    await expect(hojaEditar.getByLabel("Materia")).toBeDisabled();
    await hojaEditar.getByRole("button", { name: "Cancelar" }).click();

    // Desactivar pide confirmación explicando qué pasa con las colas ya en curso.
    const filaOperatoria = page.getByRole("listitem").filter({ hasText: "Operatoria dental — caries simples" });
    await filaOperatoria.getByRole("button", { name: "Desactivar" }).click();
    const dialogoDesactivar = page.getByRole("dialog");
    await expect(dialogoDesactivar.getByText(/no admite anotaciones nuevas/)).toBeVisible();
    await dialogoDesactivar.getByRole("button", { name: "Desactivar canal" }).click();
    await expect(page.getByText('Se desactivó el canal "Operatoria dental — caries simples".')).toBeVisible();

    // Se reactiva sin confirmación.
    await page
      .getByRole("listitem")
      .filter({ hasText: "Operatoria dental — caries simples" })
      .getByRole("button", { name: "Activar" })
      .click();
    await expect(page.getByText('Se activó el canal "Operatoria dental — caries simples".')).toBeVisible();

    // El 400 del nombre repetido es a propósito: el navegador lo registra en la consola.
    expect(errores.filter((e) => !e.includes("status of 400"))).toEqual([]);
  });
});

//FRO-01: la cuenta AdminFacultad existe y entra al panel.
// La prueba de autorización usa a diego (Cliente), no a facultad: canales y
// colas todavía no se habilitan para AdminFacultad (eso es la pieza 2).
test.describe("rol AdminFacultad", () => {
  test("AdminFacultad inicia sesión y entra al panel", async ({ page }) => {
  await loginComo(page, "facultad");
  await page.goto("/panel");
  await expect(page.getByRole("heading", { level: 1, name: "Panel de Facultad" })).toBeVisible();
  await expect(page.getByText("Esta sección no es para tu cuenta")).toHaveCount(0);
});

test("el formulario de login lleva a AdminFacultad a su panel", async ({ page }) => {
  await page.goto("/login");
  await page.getByLabel("Email").fill("facultad@demo.com");
  await page.getByLabel("Contraseña").fill("demo123");
  await page.getByRole("button", { name: "Ingresar" }).click();
  await expect(page).toHaveURL(/\/panel$/);
  await expect(page.getByRole("heading", { level: 1, name: "Panel de Facultad" })).toBeVisible();
});


  test("un cliente sigue sin acceso a /panel/admin", async ({ page }) => {
    await loginComo(page, "diego");
    await page.goto("/panel/admin");
    await expect(page.getByText("Esta sección no es para tu cuenta")).toBeVisible();
  });

  test("la API del mock autentica a facultad y rechaza al resto", async ({ request }) => {
    const API = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:3391";

    // La cuenta nueva existe y la identidad trae el rol.
    const perfil = await request.get(`${API}/api/perfil/yo`, {
      headers: { Authorization: `Bearer ${tokenDe("facultad")}` },
    });
    expect(perfil.status()).toBe(200);
    expect((await perfil.json()).roles).toContain("AdminFacultad");

    // Sin sesión: 401 en una ruta de Admin.
    const sinSesion = await request.get(`${API}/api/admin/colas/plantones`);
    expect(sinSesion.status()).toBe(401);

    // Con un Cliente: 403. No se usa facultad acá a propósito.
    const conCliente = await request.get(`${API}/api/admin/colas/plantones`, {
      headers: { Authorization: `Bearer ${tokenDe("diego")}` },
    });
    expect(conCliente.status()).toBe(403);
  });
});

test.describe("panel admin: usuarios de facultad", () => {
  test.beforeEach(async ({}, testInfo) => {
    if (testInfo.project.name !== "mobile-light") test.skip();
  });

  test("lista, crea y da de baja una cuenta", async ({ page }) => {
    await loginComo(page, "admin", undefined, `fac-usuarios-${Date.now()}`);
    await page.goto("/panel/admin/facultad");
    await expect(page.getByRole("heading", { level: 1, name: "Usuarios de facultad" })).toBeVisible();
    await expect(page.getByText("Secretaría de Odontología")).toBeVisible();

    await page.getByRole("button", { name: "Nueva cuenta" }).click();
    await page.getByLabel("Nombre y apellido").fill("Nueva cátedra");
    await page.getByLabel("Email").fill("nueva@facultad.edu.ar");
    await page.getByLabel("Contraseña inicial").fill("secreto1");
    await page.getByRole("button", { name: "Crear cuenta" }).click();
    await expect(page.getByText("Se creó la cuenta de Nueva cátedra.")).toBeVisible();
    await expect(page.getByRole("heading", { name: "Nueva cátedra" })).toBeVisible();

    const fila = page.locator("li").filter({ hasText: "Nueva cátedra" });
    await fila.getByRole("button", { name: "Dar de baja a Nueva cátedra" }).click();
    await expect(page.getByText("Se dio de baja la cuenta de Nueva cátedra.")).toBeVisible();
    await expect(fila.getByText("Dada de baja")).toBeVisible();
  });

  test("un cliente no entra por URL", async ({ page }) => {
    await loginComo(page, "diego");
    await page.goto("/panel/admin/facultad");
    await expect(page.getByText("Esta sección no es para tu cuenta")).toBeVisible();
  });
});

test.describe("FRO-01: acceso de AdminFacultad", () => {
  test.beforeEach(async ({}, testInfo) => {
    if (testInfo.project.name !== "mobile-light") test.skip();
  });

  test("ve la sección Facultad y entra a canales y colas", async ({ page }) => {
    await loginComo(page, "facultad");
    await page.goto("/panel");
    await page.locator('header button[aria-haspopup="dialog"]').click();
    await expect(page.getByRole("dialog").getByRole("link", { name: "Clases de diagnóstico" })).toBeVisible();
    await expect(page.getByRole("dialog").getByRole("link", { name: "Tipos de clase" })).toBeVisible();

    await page.goto("/panel/admin/canales");
    await expect(page.getByRole("heading", { level: 1, name: "Canales del Banco de Turnos" })).toBeVisible();
    const endodoncia = page.getByRole("listitem").filter({ hasText: "Endodoncia — tratamiento de conducto" });
    await expect(endodoncia.getByText("Inactivo")).toBeVisible();

    await page.goto("/panel/admin/colas");
    await expect(page.getByRole("heading", { level: 1, name: "Colas y sanciones" })).toBeVisible();
    await expect(page.getByRole("link", { name: "Volver a ingresos" })).toHaveCount(0);
    await expect(page.getByRole("link", { name: "Volver al panel" })).toBeVisible();
  });
  test("no entra a verificaciones ni a ingresos", async ({ page }) => {
    await loginComo(page, "facultad");
    for (const ruta of ["/panel/admin", "/panel/admin/verificaciones"]) {
      await page.goto(ruta);
      await expect(page.getByText("Esta sección no es para tu cuenta")).toBeVisible();
    }
  });

  test("un cliente no ve la sección ni entra por URL", async ({ page }) => {
    await loginComo(page, "diego");
    await page.goto("/panel/admin/canales");
    await expect(page.getByText("Esta sección no es para tu cuenta")).toBeVisible();
    await page.goto("/panel/admin/colas");
    await expect(page.getByText("Esta sección no es para tu cuenta")).toBeVisible();
  });

  test("la API habilita canales y colas a facultad", async ({ request }) => {
    const API = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:3391";
    // Sufijo único: el mock guarda las suspensiones por token y se reutiliza entre
    // corridas locales (reuseExistingServer). Sin esto, levantar la suspensión 1 en
    // una corrida anterior hace que esta prueba reciba un 400 en la siguiente.
    const headers = { Authorization: `Bearer ${tokenDe("facultad")}-suspensiones-${Date.now()}` };

    const canales = await request.get(`${API}/api/canales?incluirInactivos=true`, { headers });
    expect(canales.status()).toBe(200);
    expect((await canales.json()).some((c: { activo: boolean }) => !c.activo)).toBe(true);

    const plantones = await request.get(`${API}/api/admin/colas/plantones`, { headers });
    expect(plantones.status()).toBe(200);

    const levantar = await request.post(`${API}/api/admin/suspensiones/1/levantar`, { headers });
    expect(levantar.status()).toBe(200);
    expect((await levantar.json()).levantadaPorUsuarioId).toBe(40);
  });
});

test.describe("panel facultad: clases de diagnóstico", () => {
  const fila = (page: import("@playwright/test").Page, texto: string) =>
    page.locator("tr, li").filter({ hasText: texto }).filter({ visible: true });

  test("la lista muestra lugares, espera y estado, y el menú lleva a la pantalla", async ({
    page,
  }) => {
    await loginComo(page, "facultad", undefined, `clases-lista-${Date.now()}`);
    await page.goto("/panel");
    await page.locator('header button[aria-haspopup="dialog"]').click();
    await page
      .getByRole("dialog")
      .getByRole("link", { name: "Clases de diagnóstico" })
      .click();
    await expect(
      page.getByRole("heading", { level: 1, name: "Clases de diagnóstico" })
    ).toBeVisible();

    // Llena, con tres personas en espera.
    const llena = fila(page, "Diagnóstico de cirugía bucal");
    await expect(llena.getByText("20 de 20 lugares ocupados")).toBeVisible();
    await expect(llena.getByText("3 en espera")).toBeVisible();
    await expect(llena.getByText("Publicada")).toBeVisible();

    // Realizada (2020): ya empezó, así que no se puede editar ni cancelar.
    const realizada = fila(page, "2 de 15 lugares ocupados");
    await expect(realizada.getByText("Realizada")).toBeVisible();
    await expect(realizada.getByRole("button")).toHaveCount(0);

    const cancelada = fila(page, "0 de 25 lugares ocupados");
    await expect(cancelada.getByText("Cancelada")).toBeVisible();
    await expect(cancelada.getByRole("button")).toHaveCount(0);
  });

  test("publica, edita y cancela una clase", async ({ page }) => {
    // Token propio: lo que se publique, edite o cancele acá no toca lo que ven las demás pruebas.
    await loginComo(page, "facultad", undefined, `clases-${Date.now()}`);
    const errores = capturarErroresDeConsola(page);
    await page.goto("/panel/facultad");
    await expect(
      page.getByRole("heading", { level: 1, name: "Clases de diagnóstico" })
    ).toBeVisible();

    // Publicar: el cliente valida antes de llamar al backend.
    await page.getByRole("button", { name: "Publicar clase" }).click();
    const hoja = page.getByRole("dialog");
    await expect(hoja.getByLabel("Carrera", { exact: true })).toBeVisible();
    await hoja.getByRole("button", { name: "Publicar clase" }).click();
    await expect(hoja.getByText("Elegí la carrera.")).toBeVisible();
    await expect(
      hoja.getByText("El cupo tiene que ser mayor a cero.")
    ).toBeVisible();

    await hoja
      .getByLabel("Carrera", { exact: true })
      .selectOption({ label: "Odontología" });
    await hoja.getByLabel("Título").fill("Clase de prueba de la cátedra");
    await hoja.getByLabel("Fecha de la clase").fill("2099-07-15");
    await hoja.getByLabel("Hora de inicio").fill("09:00");
    await hoja.getByLabel("Lugar").fill("Aula 3");
    await hoja.getByLabel("Cupo", { exact: true }).fill("20");
    await hoja.getByLabel("Inscripción desde (fecha)").fill("2099-06-01");
    await hoja.getByLabel("Inscripción desde (hora)").fill("00:00");
    // Cierra después de que empieza la clase: lo ataja el cliente.
    await hoja.getByLabel("Inscripción hasta (fecha)").fill("2099-07-16");
    await hoja.getByLabel("Inscripción hasta (hora)").fill("10:00");
    await hoja.getByRole("button", { name: "Publicar clase" }).click();
    await expect(
      hoja.getByText(
        "La inscripción tiene que cerrar antes de que empiece la clase."
      )
    ).toBeVisible();

    await hoja.getByLabel("Inscripción hasta (fecha)").fill("2099-07-13");
    await hoja.getByLabel("Inscripción hasta (hora)").fill("23:59");
    await hoja.getByRole("button", { name: "Publicar clase" }).click();
    await expect(
      page.getByText('Se publicó la clase "Clase de prueba de la cátedra".')
    ).toBeVisible();
    const nueva = fila(page, "Clase de prueba de la cátedra");
    await expect(nueva.getByText("0 de 20 lugares ocupados")).toBeVisible();

    // Editar una con inscriptos: la hora se precarga en hora argentina (12:00 UTC = 09:00).
    const conInscriptos = fila(page, "18 de 30 lugares ocupados");
    await conInscriptos.getByRole("button", { name: "Editar" }).click();
    const hojaEditar = page.getByRole("dialog");
    await expect(
      hojaEditar.getByRole("heading", { name: "Editar la clase" })
    ).toBeVisible();
    await expect(hojaEditar.getByLabel("Fecha de la clase")).toHaveValue(
      "2099-03-10"
    );
    await expect(hojaEditar.getByLabel("Hora de inicio")).toHaveValue("09:00");

    // La carrera no se puede cambiar cuando hay inscriptos: selector deshabilitado + explicación.
    await expect(
      hojaEditar.getByLabel("Carrera", { exact: true })
    ).toBeDisabled();
    await expect(
      hojaEditar.getByText(
        "Si la clase ya tiene inscriptos, no se puede cambiar la carrera."
      )
    ).toBeVisible();

    // El cupo no baja de lo ocupado (lo ataja el cliente).
    await hojaEditar.getByLabel("Cupo", { exact: true }).fill("10");
    await hojaEditar.getByRole("button", { name: "Guardar cambios" }).click();
    await expect(
      hojaEditar.getByText(
        "No podés bajar el cupo a menos de 18, que son los lugares ocupados."
      )
    ).toBeVisible();

    await hojaEditar.getByLabel("Cupo", { exact: true }).fill("35");
    await hojaEditar
      .getByLabel("Título")
      .fill("Clase de diagnóstico (editada)");
    await hojaEditar.getByRole("button", { name: "Guardar cambios" }).click();
    await expect(
      page.getByText(
        'Se guardaron los cambios de "Clase de diagnóstico (editada)".'
      )
    ).toBeVisible();
    await expect(
      fila(page, "Clase de diagnóstico (editada)").getByText(
        "18 de 35 lugares ocupados"
      )
    ).toBeVisible();

    // Cancelar pide confirmación y dice qué pasa con las inscripciones.
    const llena = fila(page, "Diagnóstico de cirugía bucal");
    await llena.getByRole("button", { name: "Cancelar" }).click();
    const dialogo = page.getByRole("dialog");
    await expect(
      dialogo.getByText(/no se genera ninguna sanción/)
    ).toBeVisible();
    await expect(
      dialogo.getByText("Ahora hay 20 lugares ocupados y 3 en espera.")
    ).toBeVisible();
    await dialogo.getByRole("button", { name: "Cancelar clase" }).click();
    await expect(
      page.getByText('Se canceló la clase "Diagnóstico de cirugía bucal".')
    ).toBeVisible();
    await expect(llena.getByText("Cancelada")).toBeVisible();
    await expect(llena.getByRole("button")).toHaveCount(0);

    expect(errores).toEqual([]);
  });
});

test.describe("panel facultad: inscriptos y asistencia", () => {
  // La fila (tabla en escritorio, tarjeta en celular) que muestra ese texto.
  const fila = (page: import("@playwright/test").Page, texto: string) =>
    page.locator("tr, li").filter({ hasText: texto }).filter({ visible: true });

  test("ve los inscriptos, marca la asistencia y la corrige", async ({ page }) => {
    await loginComo(page, "facultad", undefined, `inscriptos-${Date.now()}`);
    await page.goto("/panel/facultad");
    // Clase realizada de 2020: 2 confirmados, 1 que asistió, 1 ausente y 1 cancelada.
    await fila(page, "2 de 15 lugares ocupados").getByRole("link", { name: /Ver inscriptos/ }).click();
    await expect(page).toHaveURL(/\/panel\/facultad\/3$/);

    const juan = fila(page, "Juan Pérez");
    await expect(juan).toContainText("30123456");
    await expect(juan.getByText("Confirmada", { exact: true })).toBeVisible();
    await expect(page.getByText("null")).toHaveCount(0);

    const asistio = juan.getByRole("button", { name: "Marcar que Juan Pérez asistió", exact: true });
    await asistio.click();
    await expect(page.getByText("Juan Pérez: asistió.")).toBeVisible();
    await expect(asistio).toHaveAttribute("aria-pressed", "true");
    await expect(juan.getByText("Confirmada", { exact: true })).toHaveCount(0);

    // Corregir: Luis figuraba como que asistió.
    const luis = fila(page, "Luis Acosta");
    const luisNo = luis.getByRole("button", { name: "Marcar que Luis Acosta no asistió", exact: true });
    await expect(luis.getByRole("button", { name: "Marcar que Luis Acosta asistió", exact: true })).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    await luisNo.click();
    await expect(page.getByText("Luis Acosta: no asistió.")).toBeVisible();
    await expect(luisNo).toHaveAttribute("aria-pressed", "true");

    // La inscripción cancelada no lleva botones, y lo marcado queda guardado.
    await expect(fila(page, "Pedro Núñez").getByRole("button")).toHaveCount(0);
    await page.reload();
    await expect(
      fila(page, "Juan Pérez").getByRole("button", { name: "Marcar que Juan Pérez asistió", exact: true }),
    ).toHaveAttribute("aria-pressed", "true");
  });

  test("antes de la hora de inicio no se marca la asistencia", async ({ page }) => {
    await loginComo(page, "facultad", undefined, `inscriptos-futura-${Date.now()}`);
    await page.goto("/panel/facultad/1");
    await expect(page.getByText("La asistencia se marca desde que empieza la clase.")).toBeVisible();
    await expect(fila(page, "Marta Gómez")).toBeVisible();
    await expect(page.getByRole("button", { name: /^Marcar que/ })).toHaveCount(0);
  });

  test("una clase que no existe muestra el error y no rompe", async ({ page }) => {
    await loginComo(page, "facultad", undefined, `inscriptos-error-${Date.now()}`);
    await page.goto("/panel/facultad/999");
    await expect(page.getByText("No pudimos cargar los inscriptos")).toBeVisible();
    await expect(page.getByText("No existe la clase de diagnóstico.")).toBeVisible();
  });

  test("un cliente no entra por URL", async ({ page }) => {
    await loginComo(page, "diego");
    await page.goto("/panel/facultad/3");
    await expect(page.getByText("Esta sección no es para tu cuenta")).toBeVisible();
  });
});