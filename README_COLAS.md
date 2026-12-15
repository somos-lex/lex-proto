# Colas del Banco de Turnos — emparejamiento automático en LEX

## Qué es y por qué convive con el modelo actual

El Banco de Turnos (`README_PRACTICAS.md`) funciona como **publicar → inscribirse**: el
estudiante fija fecha y hora, y un paciente se inscribe en ese turno concreto. Las colas
agregan un segundo camino, para cuando a nadie le urge una fecha puntual: estudiantes y
pacientes se anotan en un **canal** (el tipo de práctica, ej. "Operatoria dental — caries
simples") con sus franjas horarias semanales, y el sistema los **empareja** solo cuando hay
uno de cada lado con un horario en común.

Sigue sin tocar dinero, igual que el Banco actual: sin `Pago`, `Trabajo`, `Sesion`, `Turno`
ni comisión, y sin FK hacia esas tablas. Cuando un emparejamiento se confirma, crea una
`PracticaClinica` ya `Cubierta` con su `InscripcionPractica`: a partir de ahí, asistencia,
constancia y verificación pública son exactamente las del Banco actual. Las colas solo
deciden *quién se encuentra con quién y cuándo*; el resto del módulo no se duplica.

## Modelo

| Tabla | Para qué | Decisiones |
| --- | --- | --- |
| `canal_practica` | El tipo de práctica, curado por un admin y atado a una `Materia` (que ya trae carrera y año mínimo). | UNIQUE `(materia_id, nombre)`. Lleva `tipo_paciente`, `duracion_minutos`, `requisitos_previos` y baja lógica `activo`. |
| `entrada_cola` | Alguien esperando en un canal, de cualquiera de los dos lados (discriminador `lado`). | `estudiante_id` solo si `Estudiante`; `cliente_id` + `paciente_id` solo si `Paciente` (CHECK `ck_entrada_cola_lado`). Orden de espera por `fecha_ingreso`. `vence_en` = ingreso + 45 días (renovable); se resuelve a `Cancelada` al leer, no se persiste como vencida. |
| `franja_entrada` | Franja semanal (día + horas locales AR) de una entrada. Hasta 14 por entrada, cada una ≥ la duración del canal. | Propia de la cola, **no** reutiliza `DisponibilidadEstudiante` (esa es global y alimenta Clase/Salud; mezclarla haría que anotarse acá bloqueara horarios de otro producto). |
| `emparejamiento` | Un estudiante y un paciente unidos en una propuesta: horario, plazos, quién aceptó/reconfirmó. | Al confirmarse apunta a la `practica_clinica` creada (`practica_clinica_id`). |
| `planton` | Cada falta registrada, con motivo y el emparejamiento que la originó. | — |
| `suspension_canal` | Suspensión vigente de una persona en un canal. | `levantada_por_usuario_id` + `levantada_en` (migración `LevantarSuspensionCanal`): el admin puede levantarla antes de tiempo dejando constancia de quién y cuándo. |

Se agrega además `practica_clinica.emparejamiento_id` (nullable): marca que esa práctica
nació de una cola, y es el gancho que usan los tres puntos de integración de más abajo.

Dos migraciones (aditivas, todo nullable en tablas existentes, reversibles sin pérdida):
`ColasBancoDeTurnos` (todo el modelo) y `LevantarSuspensionCanal` (las dos columnas de
arriba, agregada después para que el admin pudiera dejar constancia de quién levantó la
sanción).

`ColasBancoDeTurnos` arranca con una limpieza idempotente (`DROP TABLE IF EXISTS ... CASCADE`)
de un primer intento de canales (`CanalesBancoDeTurnos`, rama `wip/canales-nov16`, nunca
mergeada) que quedó aplicado en la base real de Supabase con otro esquema y chocaba de nombre
con `canal_practica` y compañía. En una base limpia, o en una que ya tiene aplicado el esquema
nuevo, esos `DROP IF EXISTS` no encuentran nada. Cubierto por
`tests/Lex.Api.Tests/Colas/MigracionLimpiaCanalesViejosTests.cs`.

Garantías que viven en la base, con el mismo criterio que el índice único de
`inscripcion_practica`: el service da el mensaje claro, la base impide el estado imposible,
y la violación (SQLSTATE 23505) se atrapa con `ErroresPostgres` y se devuelve como 400.

| Índice | Garantiza |
| --- | --- |
| UNIQUE `(canal_id, estudiante_id)` WHERE `estado IN ('Esperando','EnPropuesta')` | Estudiante: una entrada activa por canal. |
| UNIQUE `(canal_id, paciente_id)` WHERE `estado IN ('Esperando','EnPropuesta')` | Paciente: una entrada activa por paciente y canal (un cliente con varios pacientes puede tener varias entradas). |
| UNIQUE `(entrada_estudiante_id)` / `(entrada_paciente_id)` WHERE `estado IN ('PendienteAceptacion','Confirmado')` | Una entrada no queda en dos emparejamientos vivos a la vez. |

## Estados

```
EntradaCola:  Esperando ──(emparejada)──► EnPropuesta ──(ambos aceptan)──► Emparejada
                  │   ▲                        │
                  │   └──(la otra parte falla, conserva lugar)
                  └──(cancela / vence / suspendida)──► Cancelada
              EnPropuesta ──(falla ella misma)──► Cancelada

Emparejamiento: PendienteAceptacion ──(ambos aceptan)──► Confirmado ──(asistencia)──► Realizado
                        │                                    │
                        └──(rechazo o vence el plazo)──► Caído ◄──(no reconfirma, o cancela)
```

`Caído` guarda `motivo_caida` y `parte_responsable` (`Estudiante`/`Paciente`/`Ambos`/
`Ninguna`); de ahí sale quién recibe el plantón y quién vuelve a `Esperando` **con su
`fecha_ingreso` original** (no se renueva: la cola no castiga a quien cumplió). Quien falla
sale de la cola — para volver tiene que anotarse de nuevo, al final.

Los motivos de caída son `Rechazado`, `NoAceptado`, `NoReconfirmo`, `Cancelado` y
**`CanceladoAnticipado`**. Este último es el que distingue, al cancelar un turno ya
confirmado, si todavía queda margen (`CanceladoAnticipado`: pierde el lugar pero sin
plantón) o si ya reconfirmó y faltan menos de 24 h (`Cancelado`: con plantón). Sin este
motivo separado, reconfirmar y cancelar a último momento esquivaría la sanción.

Los estados de `PracticaClinica`/`InscripcionPractica` no cambian: una práctica nacida de
una cola nace `Cubierta`, y si el emparejamiento cae después, pasa a `Cancelada` — **nunca**
vuelve a `Publicada`, porque no la publicó nadie.

## Reglas (plazos, plantones, sanciones)

- **Horizonte de búsqueda**: 28 días. **Anticipación mínima**: nunca se propone un horario
  con menos de 48 h desde que se procesa el canal — así siempre entra el plazo de
  aceptación (24 h) y la ventana de reconfirmación.
- **Dos confirmaciones**: aceptar la propuesta (24 h desde que se crea) y reconfirmar hasta
  24 h antes del turno. El paciente, al reconfirmar, no vuelve a tildar los requisitos: ya
  los aceptó al anotarse.
- **Vigencia de una entrada**: 45 días desde que se anota, renovable sin perder la
  `fecha_ingreso`.
- **Qué cuenta como plantón**: no aceptar a tiempo, no reconfirmar a tiempo, cancelar
  después de reconfirmar y con menos de 24 h para el turno, o que el paciente figure
  `NoAsistio`. **No** es plantón rechazar a tiempo ni cancelar antes de la ventana de
  reconfirmación (`CanceladoAnticipado`) — se pierde el lugar, pero no se suma falta. El
  estudiante que no registra la asistencia tampoco suma plantón (no existe un "no asistió"
  para el estudiante).
- **Sanción**: al tercer plantón del mismo usuario, en el mismo canal, dentro de los últimos
  90 días y posteriores a su última suspensión, se crea una `suspension_canal` de 30 días.
  Rige igual para estudiantes y pacientes. Una suspensión vigente impide **anotarse de
  nuevo** en ese canal (400 con la fecha de fin); no afecta otros canales ni el Banco
  actual, y una entrada activa previa se conserva hasta que se resuelva. El admin puede
  levantarla antes de tiempo (`POST /api/admin/suspensiones/{id}/levantar`), dejando
  registrado quién y cuándo.
- **Todos los umbrales son configurables** (`ColasOptions`, sección `Colas` en
  `appsettings`): `HorizonteBusquedaDias` (28), `AnticipacionMinimaHoras` (48),
  `PlazoAceptacionHoras` (24), `ReconfirmacionHastaHorasAntes` (24), `VigenciaEntradaDias`
  (45), `PlantonesParaSuspender` (3), `VentanaPlantonesDias` (90), `DuracionSuspensionDias`
  (30).

### El interruptor: `Colas:SancionesActivas`

El repo no tiene notificaciones (ni email ni push): el sistema da 24 h para aceptar una
propuesta y castigaría a quien no se enteró de que existe. Por eso **sale en `false`**: los
plantones se registran igual, pero no se crean suspensiones, hasta que exista una forma de
avisar a las personas fuera de la app. Mientras tanto, el aviso vive dentro de la propia app
(ver frontend) y en un endpoint de admin que lista a quién habría que avisar
(`GET /api/admin/colas/por-avisar`), con el mismo espíritu que el `por-recordar` del Banco
actual.

## Emparejamiento y concurrencia

Un único procedimiento, `ProcesarCanalAsync(canalId, ahora)` (`Features/Colas/Motor/`), deja
el canal en un estado consistente: resuelve vencimientos (propuestas sin aceptar, confirmados
sin reconfirmar, entradas vencidas) y después intenta emparejar. Todo lo demás — anotarse,
aceptar, rechazar, reconfirmar, leer `mías` — termina llamándolo dentro de su propia
transacción.

- **Bloqueo por canal**: `pg_advisory_xact_lock` (clase propia, `BloqueoCanal`), tomado
  dentro de la transacción y liberado al terminar (commit o rollback). Serializa todos los
  cambios de una cola; si el bloqueo fallara u omitiera por un bug, los índices únicos
  parciales son la red de seguridad.
- **Emparejamiento**: se ordenan las entradas `Esperando` por antigüedad; para la más
  antigua sin pareja se busca, en el lado opuesto y también por antigüedad, la primera
  compatible (sin suspensión, no es la misma persona, el estudiante sigue habilitado para la
  materia, y hay un horario libre en común que no choca con otra práctica o emparejamiento
  vivo de ninguno de los dos). **No es FIFO estricto**: quien no tiene franja en común no
  traba a los demás.
- **El motor no guarda por su cuenta** (`IProcesadorCanal`, en `Features/Colas/Motor/`):
  quien lo llama hace el único `SaveChanges` de su operación, porque es ese llamador el que
  sabe traducir una violación de índice único a un 400 claro. Por el mismo motivo,
  `PlantonService` tiene dos métodos — `RegistrarAsync` (guarda por su cuenta, para llamadas
  sueltas) y `RegistrarSinGuardarAsync` (usado desde dentro del motor y de `CaidaEmparejamiento`,
  para no guardar dos veces).
- **El tiempo sin scheduler**: igual que `PracticaClinica.Vencida`, los vencimientos se
  resuelven cuando algo toca el canal o se lee `mías` — no antes. El re-emparejamiento
  tampoco es inmediato: si alguien queda liberado por el plantón ajeno de otro, recién se lo
  vuelve a emparejar cuando algo mueva ese canal. En canales con poco movimiento puede
  tardar. El gancho para no depender solo de eso: `POST /api/internal/colas/procesar`.

## Endpoints

| Endpoint | Acceso |
| --- | --- |
| `GET /api/canales?carreraId=` | Público. Cuántos esperan de cada lado, sin nombres. Admin o AdminFacultad pueden sumar `incluirInactivos=true`; a los demás se les ignora. |
| `GET /api/canales/{id}` | Público. Requisitos previos y duración. |
| `POST /api/canales`, `PUT /api/canales/{id}`, `POST /api/canales/{id}/activar\|desactivar` | Admin o AdminFacultad |
| `POST /api/canales/{id}/cola/estudiante` `{ lugar, franjas[] }` | Estudiante habilitado para la materia del canal |
| `POST /api/canales/{id}/cola/paciente` `{ pacienteId, requisitosAceptados, franjas[] }` | Cliente |
| `GET /api/cola/mias` | Estudiante y/o cliente autenticado |
| `PUT /api/cola/{id}/franjas` | Dueño, solo en `Esperando` |
| `POST /api/cola/{id}/renovar` | Dueño, solo en `Esperando` |
| `POST /api/cola/{id}/cancelar` | Dueño, solo en `Esperando` |
| `GET /api/emparejamientos/mios` | Cualquiera de las dos partes |
| `POST /api/emparejamientos/{id}/aceptar` | Parte, solo `PendienteAceptacion` |
| `POST /api/emparejamientos/{id}/rechazar` | Parte, solo antes de confirmarse (sin plantón) |
| `POST /api/emparejamientos/{id}/reconfirmar` | Parte, solo `Confirmado` |
| `GET /api/admin/colas/plantones` | Admin o AdminFacultad, paginado, filtrable por canal y usuario |
| `GET /api/admin/colas/suspensiones` | Admin o AdminFacultad, paginado, filtrable por canal, usuario y vigencia (`soloVigentes`, por defecto `true`) |
| `POST /api/admin/suspensiones/{id}/levantar` | Admin o AdminFacultad |
| `GET /api/admin/colas/por-avisar` | Admin o AdminFacultad |
| `POST /api/internal/colas/procesar` | Secreto en el header `X-Colas-Secreto`; sin `Colas:SecretoProcesamiento` configurado responde **404** (no se expone por accidente). **Sin cablear a ningún cron.** |

`AdminFacultad` es el rol de las cuentas de facultad (ODO-01): ver `ARQUITECTURA.md`, §11.3-bis.

Mismo estilo que el resto de la API: rutas por id con `{id:int}`, 404 en lugar de 403 para
lo ajeno, un solo `SaveChanges` por operación.

## Los tres puntos de integración con el flujo actual

El módulo vive aparte (`Features/Colas/`), pero toca tres lugares del Banco actual:

1. **`PracticaClinica.EmparejamientoId`** (columna nueva): marca el origen de la práctica.
2. **Cancelar una inscripción o una práctica** (`InscripcionService`, `PracticaService`): si
   la práctica tiene `EmparejamientoId`, cancelar **no** la devuelve a `Publicada` (nadie la
   publicó); en cambio delega en `IEmparejamientoService.CaerAsync`, que decide el motivo
   (`Cancelado` vs `CanceladoAnticipado`, según si ya reconfirmó y con cuánto margen), cae el
   emparejamiento, cancela la práctica/inscripción y hace volver a la cola a quien
   corresponda.
3. **Registrar asistencia** (`PracticaService.RegistrarAsistenciaAsync`): si la práctica
   viene de una cola, el `Emparejamiento` pasa a `Realizado` **tanto si asistió como si no**
   (si solo cerrara en `NoAsistio`, uno con asistencia quedaría `Confirmado` para siempre y
   el motor reventaría la próxima vez que algo tocara el canal, al asumir que un `Confirmado`
   vencido siempre tiene a alguien sin reconfirmar). Si el paciente figura `NoAsistio`, además
   se registra el plantón correspondiente.

El resto — publicación, constancias, verificación pública, la bandeja del admin — no se
toca. Para evitar duplicar reglas, el motor reutiliza `ServicioPublicacionValidator`, el
criterio de materia habilitada y la conversión de horas locales de Argentina.

## Frontend

- **`/practicas`**: dos pestañas, "Prácticas publicadas" (lo actual) y **"Canales"** (lista
  de canales con cuánto espera de cada lado).
- **`/canales/[id]`**: detalle, requisitos previos, y "Anotarme" (abre una hoja con franjas
  horarias, lugar o paciente, y el check de requisitos).
- **`/panel/espera`** ("Mis esperas"): entradas activas (con antigüedad y franjas editables),
  propuestas y turnos por confirmar, propuestas caídas, e historial.
- **Inicio del panel** (`/panel`): un bloque "Propuestas del Banco de Turnos" arriba de
  "Próximo paso", con las mismas tarjetas de propuesta.
- **Contador unificado**: el botón "Menú", el cajón, el lateral y la barra inferior comparten
  un solo contador de "cosas donde te toca actuar" (trabajos + propuestas/reconfirmaciones
  pendientes), vía `lib/pendientes.ts`.
- Reglas de UX: todo horario en hora de Argentina (`lib/fechas.ts`); una suspensión se
  explica con la fecha en que termina, no con un error genérico; nunca la palabra "escrow".

### Pantalla de admin: colas y sanciones

Ticket 12, parte C. `/panel/admin/colas` ("Colas y sanciones"), solo
`RequireRole roles={["Admin"]}`, con los tokens y componentes de `components/ds/` (nada de
la paleta vieja del intento previo en `wip/canales-nov16`). Convive con
`/panel/admin/canales` (parte B del mismo ticket, ver su propia documentación), que cubre
alta, edición y activar/desactivar canales.

Tres secciones con un control "Segmentado" por estado (no por URL, porque cambian
contenido en la misma pantalla, no de ruta):
  - **Por avisar** (`GET /api/admin/colas/por-avisar?horas=`): ventana elegible (12/24/48/72
    h), propuestas por vencer y reconfirmaciones próximas, con quién falta responder y un
    botón "Copiar emails" por fila y por lista — no hay envío de avisos por email en el
    producto, así que esto es el insumo para avisar a mano.
  - **Plantones** (`GET /api/admin/colas/plantones`): historial paginado, filtrable por
    canal y por id de usuario (no hay buscador de personas en el backend), con los motivos
    en español (`etiquetaMotivoPlanton` en `lib/colasAdmin.ts`).
  - **Suspensiones** (`GET /api/admin/colas/suspensiones`, parte A del ticket 12): vigentes
    por defecto, con un botón para ver "Todas" (historial), y "Levantar" por fila
    (`POST /api/admin/suspensiones/{id}/levantar`) con diálogo de confirmación y Toast. Con
    `Colas:SancionesActivas` en `false` (el valor por defecto) esta lista está vacía: el
    estado vacío lo explica en vez de parecer un error.

  `lib/colasAdmin.ts` espeja `ColasAdminDtos.cs`/`ColasAdminController.cs`. Tabla real
  (con encabezados) desde 1024 px; tarjetas en mobile, para no forzar una tabla angosta en
  390 px.

## Qué queda fuera (de esta etapa)

- **Las sanciones activas** (`Colas:SancionesActivas = true`): el interruptor existe, pero
  encenderlo es una decisión de producto pendiente de que haya cómo avisar a las personas
  fuera de la app.
- **El cron externo**: el gancho de procesamiento (`POST /api/internal/colas/procesar`)
  existe y está protegido, pero no está cableado a ningún scheduler (ni GitHub Actions ni
  otro). Sin él, el re-emparejamiento y la resolución de vencimientos dependen de que algo
  toque el canal.
- **Envío de avisos** (email/push): no hay infraestructura de notificaciones en el repo;
  `por-avisar` es el gancho para que algo externo los use.
- **Pruebas visuales en CI**: las capturas de regresión se generan y versionan en Windows;
  activarlas en CI (que corre en Linux) es una tarea aparte, ver `frontend/e2e/README.md`.
- Lo que ya estaba fuera de alcance del Banco de Turnos (sin cambios acá): cupo mayor a un
  paciente por práctica, validación cruzada con la agenda paga, y reemplazar el flujo actual
  de publicar/inscribir — las colas son un camino *adicional*.

## Tests

Backend: `tests/Lex.Api.Tests/Colas/` (xUnit + Testcontainers + `WebApplicationFactory`),
con los casos del modelo (índices únicos, CHECK), del motor de emparejamiento (el ejemplo
del dueño, orden entre compatibles, concurrencia real con N anotaciones simultáneas,
aceptación simultánea de las dos partes, idempotencia), de aceptación/reconfirmación/caídas,
de sanciones (interruptor prendido y apagado, ventana de 90 días, umbrales configurables), de
canales y de los endpoints de admin/procesamiento interno. Un test dedicado a cada uno de los
tres puntos de integración, para fijar que el flujo actual no se rompió.

Frontend: `frontend/e2e/` (Playwright, mock-server + fixtures estables), con un recorrido de
punta a punta (anotarse en un canal → ver la propuesta en "Mis esperas" → aceptar → llegar a
la reconfirmación) y capturas de regresión de las pantallas nuevas, en 390/1440 px y
claro/oscuro. Ver `frontend/e2e/README.md`.

Para `/panel/admin/colas`, el mock-server suma una cuenta demo `admin@demo.com` (rol
`Admin`, sin equivalente real: no hay credenciales de admin compartidas) y fixtures propias
(`colas-admin-plantones.json`, `colas-admin-suspensiones.json`,
`colas-admin-por-avisar.json`). La de "por avisar" guarda horas relativas al momento de la
corrida (no fechas fijas), porque el mock-server calcula los vencimientos en vivo según la
ventana pedida, en vez de depender de `page.clock` (ver la limitación de fechas fijas en
`frontend/e2e/README.md`). Verificado a mano contra el mock en los puertos 3396/3306;
capturas en `epics/704f1081-9876-4434-854a-0277838f2fd6/artifacts/banco-de-turnos-colas/
tickets/12-admin-canales-y-sanciones/capturas/sanciones/` (no versionadas como snapshot de
regresión de Playwright: quedan pendientes de incorporar a `visual-panel.spec.ts` cuando se
integren las partes del ticket 12).

Ver también `README_PRACTICAS.md` (el Banco actual, sobre el que este módulo se apoya) y
`README_CATALOGO.md` (habilitación por carrera y año, el mismo criterio que usan los canales).

## Pantallas de admin: canales

`/panel/admin/canales` (`RequireRole roles={["Admin"]}`, `lib/canalesAdmin.ts`) es la bandeja
para manejar el catálogo de canales sin `curl`.

- **Listado**: `GET /api/canales?incluirInactivos=true` con sesión de Admin (el
  `listarCanales` público de `lib/colas.ts` no manda ese parámetro ni el token; por eso la
  función de admin es propia). Cada canal muestra nombre, materia y carrera, tipo de
  paciente, duración, "N estudiantes · M pacientes esperando" (`resumenEsperaCanal`, el mismo
  helper que usa la lista pública) y un chip de estado. Filtros por carrera y por estado
  (todos/activos/inactivos), en memoria sobre la lista ya cargada: el catálogo es chico y
  curado por un admin, no justifica ida y vuelta al servidor por cada filtro.
- **Alta y edición**: una `HojaFormulario` con materia (bloqueada al editar: las entradas y
  emparejamientos ya anotados quedaron ligados a ella), nombre, tipo de paciente, duración
  (15 a 480 minutos) y requisitos previos. Los errores del backend (nombre repetido dentro de
  la materia, duración fuera de rango) se muestran tal cual los devuelve la API.
- **Activar y desactivar**: activar es directo; desactivar pide confirmación con un `Dialogo`
  que explica que el canal deja de verse y no admite anotaciones nuevas, pero que las
  entradas que ya están esperando siguen su curso (desactivar no las toca).
- **Fuera de alcance** (ver el ticket 12 y la tabla de arriba): horarios del período, generar
  sesiones, cupo por sesión y suspender una sesión. Eso era del intento anterior
  (`wip/canales-nov16`) y depende de un modelo que este backend no tiene.
