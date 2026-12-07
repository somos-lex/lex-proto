# Smoke test manual — Colas del Banco de Turnos

Recorrido por pantalla, contra la app **desplegada**, para correr antes de mostrar las colas
a nadie. A diferencia de `SMOKE_PRACTICAS.md`, acá **sí usamos las cuentas demo**
(`@demo.com`, contraseña `Demo1234`): este módulo asume que la verificación de estudiantes ya
anda (eso lo cubre el smoke del Banco actual) y se concentra en el emparejamiento.

La base de prueba es la **real** (Supabase). Cada paso dice si escribe datos o solo lee.

Tiempo estimado: **20 minutos** para llegar al turno firme (reconfirmado). Cerrar el ciclo
completo (asistencia + constancia) necesita volver **48 horas o más después**, por la
anticipación mínima del emparejamiento — ver el cierre al final.

---

## Por qué el primer paso no tiene pantalla

El Banco de Turnos actual seedea materias, pero **ningún canal de cola**: no hay
`DbSeeder` ni `DemoService` que los cree, y **no existe pantalla de administración** para
canales, plantones ni suspensiones (los endpoints `POST /api/canales`,
`GET /api/admin/colas/plantones`, `POST /api/admin/suspensiones/{id}/levantar` y
`GET /api/admin/colas/por-avisar` son API-only). Y como Swagger solo se habilita en
`Development` (`Program.cs`), en el entorno desplegado tampoco está disponible.

Por eso el canal se crea con una llamada HTTP directa (`curl`, Postman o similar), una sola
vez. Ya creado, queda ahí para futuras rondas de este mismo smoke test.

---

## Preparación

| Qué | Detalle |
|---|---|
| URL del backend | La del backend en Render (`https://…onrender.com` o el dominio propio). Todas las rutas de abajo son relativas a ella. |
| URL del frontend | La de Vercel. Las pantallas de abajo son relativas a ella. |
| Cuenta estudiante | `sofia@demo.com` / `Demo1234` — Odontología, verificada. |
| Cuenta cliente | `veronica@demo.com` / `Demo1234` — tiene pacientes humanos (Lucas Paz, Martina Paz). |
| Cuenta Admin | La del entorno desplegado (`Lex:AdminEmail` / `Lex:AdminPassword` en Render). Sin ella no se puede crear el canal. |
| Herramienta HTTP | `curl` (o Postman/Insomnia) para los dos pasos de API del admin. |
| Navegadores | Dos perfiles separados (la sesión vive en cookies): **Perfil 1** para sofía, **Perfil 2** para verónica. |

**Opcional (recomendado).** Igual que en `SMOKE_PRACTICAS.md`, anotá estos conteos antes de
empezar; al final tienen que dar lo mismo:

```sql
SELECT (SELECT count(*) FROM pago)            AS pago,
       (SELECT count(*) FROM movimiento_pago) AS movimiento_pago,
       (SELECT count(*) FROM trabajo)         AS trabajo,
       (SELECT count(*) FROM sesion)          AS sesion,
       (SELECT count(*) FROM turno)           AS turno;
```

---

## A. El admin crea el canal — API directa (escribe)

Si ya existe un canal activo de una ronda anterior (por ejemplo "Periodoncia — smoke"),
saltá a la parte B.

1. Login del admin, para obtener el token:

   ```bash
   curl -s -X POST https://TU-BACKEND/api/auth/login \
     -H "Content-Type: application/json" \
     -d '{"email":"ADMIN_EMAIL","password":"ADMIN_PASSWORD"}'
   ```

   Copiá el `token` de la respuesta.

2. Buscá el `id` de la materia "Periodoncia" (Odontología, UNNE, año mínimo 4 — la misma
   que publica sofía en el smoke del Banco actual). El id de la carrera varía según el
   orden en que corrió el seed, así que convine listar todas y filtrar por nombre:

   ```bash
   curl -s "https://TU-BACKEND/api/materias" | python3 -m json.tool | grep -B4 '"Periodoncia"'
   ```

   Del bloque que imprime, el campo `"id"` es el que hace falta (`carreraNombre` tiene que
   decir "Odontología" e `institucionNombre` "Universidad Nacional del Nordeste (UNNE)").

3. Crear el canal:

   ```bash
   curl -s -X POST https://TU-BACKEND/api/canales \
     -H "Authorization: Bearer TOKEN_DEL_ADMIN" \
     -H "Content-Type: application/json" \
     -d '{
       "materiaId": ID_DE_PERIODONCIA,
       "nombre": "Periodoncia — smoke",
       "tipoPaciente": "Humano",
       "duracionMinutos": 60,
       "requisitosPrevios": "Traer documento de identidad (smoke)."
     }'
   ```

   La respuesta trae el `id` del canal nuevo (`canalId` de acá en adelante). ✓: responde
   `201` con `activo: true`.

> **Alternativa con pantalla.** Los tres pasos de arriba también se pueden hacer desde
> `/panel/admin/canales` (sesión de Admin): "Nuevo canal" → elegir la materia "Periodoncia" →
> nombre "Periodoncia — smoke" → paciente "Una persona" → duración 60 → requisitos "Traer
> documento de identidad (smoke)." → "Crear canal". El canal queda activo y aparece en el
> listado con "0 estudiantes esperando · 0 pacientes". Para una ronda siguiente, no hace falta
> crear uno nuevo: el filtro "Estado: Activos" ya lo muestra, y si alguien lo desactivó por
> error, "Activar" lo rehabilita sin pasar por `curl`.

---

## B. Las dos puntas se anotan — pantalla (escribe)

Para que el emparejamiento encuentre un hueco **sin violar la anticipación mínima de 48
horas**, las dos franjas tienen que caer el **mismo día de la semana** y a **3 días o más**
de hoy. Fijate qué día de la semana es "hoy + 3" antes de arrancar (ej. si hoy es martes, el
día a elegir es viernes) — las instrucciones de abajo lo llaman "el día elegido".

| # | Perfil | Pantalla | Qué hacer | Resultado esperado | ✓ |
|---|---|---|---|---|---|
| 1 | 1 (sofía) | `/canales/{canalId}` | Login. Abrir el link del canal (o `/practicas?tab=canales` → "Periodoncia — smoke" → Ver y anotarme). | Detalle del canal, con "Cómo está la cola ahora" en 0 y 0. | ☐ |
| 2 | 1 | Hoja de anotación | "Anotarme" → rol **Estudiante** → Lugar "Clínica de la FOUNNE, box smoke" → franja: **el día elegido**, 09:00 a 21:00 → "Anotarme en la cola". | Aviso "Ya estás en la cola.", con la franja y la fecha de vencimiento (hoy + 45 días). | ☐ |
| 3 | 2 (verónica) | `/canales/{canalId}` | Login. Mismo canal. | "1 estudiante esperando · 0 pacientes". | ☐ |
| 4 | 2 | Hoja de anotación | "Anotarme" → rol **Paciente** → elegir **Lucas Paz** → tildar requisitos → franja: **el mismo día elegido**, 09:00 a 21:00 → "Anotarme en la cola". | Aviso "Ya estás en la cola." | ☐ |
| 5 | 1 o 2 | `/panel/espera` | Recargar (dispara el emparejamiento: no hay scheduler, se resuelve al leer). | Aparece una tarjeta en "Propuestas y turnos por confirmar", con la fecha propuesta (el día elegido, hora dentro de 09:00–21:00), "Para aceptar" con cuenta regresiva de 24 h. | ☐ |

---

## C. Aceptar de los dos lados — pantalla (escribe)

| # | Perfil | Qué hacer | Resultado esperado | ✓ |
|---|---|---|---|---|
| 6 | 1 | `/panel/espera` → tarjeta de la propuesta → "Aceptar propuesta". | Chip pasa a "Esperando a la otra parte". Todavía no hay práctica. | ☐ |
| 7 | 2 | `/panel/espera` → misma propuesta → "Aceptar propuesta". | Como las dos partes ya aceptaron: la tarjeta pasa a **"Confirmado · te toca reconfirmar"**, con "Para reconfirmar" y su propia cuenta regresiva (hasta 24 h antes del turno). | ☐ |
| 8 | 1 | `/panel/practicas` | Aparece "Periodoncia — smoke" en **"Con paciente inscripto"**, con el paciente (Lucas Paz) y "Inscripto por Verónica Paz". | ☐ |
| 9 | 2 | `/panel/inscripciones` | Aparece con el badge **"Inscripta"**. | ☐ |

---

## D. Reconfirmar de los dos lados — pantalla (escribe)

No hace falta esperar a estar cerca del turno: la reconfirmación se puede hacer apenas se
confirma, siempre que sea antes del plazo límite.

| # | Perfil | Qué hacer | Resultado esperado | ✓ |
|---|---|---|---|---|
| 10 | 1 | `/panel/espera` → "Reconfirmar asistencia". | Chip pasa a "Reconfirmaste · esperando a la otra parte". | ☐ |
| 11 | 2 | `/panel/espera` → "Reconfirmar asistencia". | Como las dos ya reconfirmaron: chip **"Turno firme"**. | ☐ |

**Hasta acá llega el smoke en una sola sesión.** El turno queda `Confirmado`, firme, igual
que cualquier turno del Banco actual con paciente inscripto.

---

## E. Cerrar el ciclo (opcional, 48 h o más después)

Una vez que pase la fecha y hora del turno, los pasos son **los mismos** que
`SMOKE_PRACTICAS.md` G y H (registrar asistencia, ver la constancia, verificarla en
`/constancias`), porque la práctica nacida de la cola es una `PracticaClinica` común desde
ese punto. Dos diferencias a confirmar ahí:

- Al registrar la asistencia, el emparejamiento de "Mis esperas" tiene que desaparecer de
  "Propuestas y turnos por confirmar" y pasar al historial como "Realizado".
- Si en cambio marcás **"El paciente no asistió"**, además de la constancia tiene que
  quedar registrado un plantón para verónica (visible solo por API, ver la sección F).

---

## F. Lo que no tiene pantalla — revisar por API (solo lectura)

No hay bandeja de admin para esto; son observaciones directas contra el backend, con el
token del admin del paso A.1.

```bash
# Plantones registrados (vacío si el smoke no llegó a generar ninguno)
curl -s "https://TU-BACKEND/api/admin/colas/plantones" -H "Authorization: Bearer TOKEN_DEL_ADMIN"

# Propuestas por vencer y reconfirmaciones próximas (el gancho para un futuro envío de avisos)
curl -s "https://TU-BACKEND/api/admin/colas/por-avisar?horas=48" -H "Authorization: Bearer TOKEN_DEL_ADMIN"
```

✓: `plantones` da lista vacía si el recorrido de B–D salió bien (nadie faltó a un plazo).
`por-avisar` puede devolver el turno de este smoke si su plazo cae dentro de la ventana.

Confirmá también que **las sanciones siguen apagadas** en este entorno
(`Colas:SancionesActivas` en la configuración de Render): con el interruptor en `false`,
tres plantones seguidos no deberían crear una `suspension_canal`. Forzar tres plantones reales
para probarlo llevaría varios días (cada uno es un plazo vencido); no está en el alcance de
este smoke.

---

## G. Nada de dinero

| # | Qué hacer | Resultado esperado | ✓ |
|---|---|---|---|
| 12 | Supabase SQL editor: volver a correr la consulta de la preparación. | Los cinco conteos son **iguales** a los de antes. Las colas no crean `Pago`, `Trabajo`, `Sesion` ni `Turno`. | ☐ |

---

## Limpieza después del ensayo

A diferencia del Banco actual, **`DemoService.reset` no conoce las tablas de colas**
(`canal_practica`, `entrada_cola`, `franja_entrada`, `emparejamiento`, `planton`,
`suspension_canal`): resetear los datos demo desde el admin **no** borra lo que generó este
smoke. Elegí una de las dos:

- **Dejarlo así**: un canal con un turno confirmado entre dos cuentas demo no desentona con
  el resto de los datos de demo (igual que las prácticas y trabajos que ya deja
  `DemoService`). Es la opción más simple si vas a repetir el smoke seguido.
- **Cancelarlo**: desde `/panel/inscripciones` (verónica) o `/panel/practicas` (sofía),
  cancelar antes de la fecha del turno. Como es **antes** de que falten 24 h, cae con
  motivo `CanceladoAnticipado` (sin plantón): la práctica y la inscripción quedan
  `Cancelada`, y quien no canceló vuelve a la cola conservando su lugar — cancelá también
  esa entrada para no dejarla esperando indefinidamente.

En cualquier caso, **no hace falta borrar el canal**: `POST /api/canales/{id}/desactivar`
(con el token del admin, o el botón "Desactivar" de `/panel/admin/canales` con su diálogo de
confirmación) alcanza para que no se pueda anotar nadie más y las rondas siguientes de este
smoke lo reactiven con `POST /api/canales/{id}/activar` (o "Activar" en la misma pantalla) en
vez de crear uno nuevo.

Si en cambio preferís borrar todo rastro, hacelo con SQL, en orden de FKs y en una
transacción (chequeá antes que `nombre` siga siendo único para este smoke):

```sql
BEGIN;

CREATE TEMP TABLE smoke_canal ON COMMIT DROP AS
  SELECT id FROM canal_practica WHERE nombre = 'Periodoncia — smoke';
CREATE TEMP TABLE smoke_entradas ON COMMIT DROP AS
  SELECT id FROM entrada_cola WHERE canal_id IN (SELECT id FROM smoke_canal);
CREATE TEMP TABLE smoke_emparejamientos ON COMMIT DROP AS
  SELECT id FROM emparejamiento WHERE entrada_estudiante_id IN (SELECT id FROM smoke_entradas);
CREATE TEMP TABLE smoke_practicas ON COMMIT DROP AS
  SELECT practica_clinica_id FROM emparejamiento WHERE id IN (SELECT id FROM smoke_emparejamientos);

DELETE FROM constancia_practica  WHERE practica_clinica_id IN (SELECT practica_clinica_id FROM smoke_practicas);
DELETE FROM inscripcion_practica WHERE practica_clinica_id IN (SELECT practica_clinica_id FROM smoke_practicas);
DELETE FROM practica_clinica     WHERE id IN (SELECT practica_clinica_id FROM smoke_practicas);
DELETE FROM planton              WHERE emparejamiento_id IN (SELECT id FROM smoke_emparejamientos);
DELETE FROM emparejamiento       WHERE id IN (SELECT id FROM smoke_emparejamientos);
DELETE FROM franja_entrada       WHERE entrada_id IN (SELECT id FROM smoke_entradas);
DELETE FROM entrada_cola         WHERE id IN (SELECT id FROM smoke_entradas);
DELETE FROM canal_practica       WHERE id IN (SELECT id FROM smoke_canal);

COMMIT;
```

No borra `suspension_canal`: con las sanciones apagadas, este smoke no debería haber creado
ninguna (confirmalo con el `SELECT` de la sección F antes de asumir que no hay nada que
limpiar ahí).

---

## H. Pantallas de admin: colas y sanciones (ticket 12, parte C)

Desde ahora, parte de la sección F **sí tiene pantalla**: `/panel/admin/colas` ("Colas y
sanciones") cubre plantones, por-avisar y suspensiones con la cuenta Admin del paso A.1 (ya
no hace falta `curl` para esos tres). Lo de "canales" (alta, edición, activar/desactivar) es
`/panel/admin/canales`, parte B del mismo ticket — ver su propia nota si existe por separado.

| # | Qué hacer | Resultado esperado | ✓ |
|---|---|---|---|
| 13 | Login como Admin. Ir a `/panel/admin/colas`. | Título "Colas y sanciones", con un control de tres secciones: "Por avisar", "Plantones" y "Suspensiones". | ☐ |
| 14 | Sección "Por avisar", ventana 24 h (o la que corresponda según cuándo corriste B–D). | Si el plazo de aceptación o de reconfirmación del paso B–D cae dentro de la ventana, aparece la propuesta con cuenta regresiva y quién falta responder, con sus emails. Botón "Copiar emails" por fila y por lista. | ☐ |
| 15 | Sección "Plantones". | Si el smoke no llegó a generar ninguno (B–D salieron bien), lista vacía con un texto que lo explica, no un error. Si forzaste uno (sección E, "no asistió"), aparece con el motivo en español ("No asistió") y la fecha. | ☐ |
| 16 | Sección "Suspensiones" (vigentes, por defecto). | Vacía, con el texto explicando que `Colas:SancionesActivas` está en `false` — no es un error. Si en este entorno alguna vez se encendió el interruptor y hay una suspensión vigente de otra ronda, "Levantar" abre un diálogo de confirmación; al confirmar, Toast y la fila pasa a "Levantada por …". | ☐ |

No hay nada que limpiar acá: estas tres secciones son de solo lectura salvo "Levantar", que
ya queda cubierto por la limpieza de suspensiones de la sección F.
