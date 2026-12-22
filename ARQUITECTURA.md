# LEX — Documento maestro de arquitectura

> Auditoría técnica de solo lectura del monorepo `lex-proto` (`github.com/somos-lex/lex-proto`).
> Auditoría original generada el **2026-07-20**, con el repo en 30 commits. **Actualizado el 2026-11-30 contra `main` (commit `38d578e`, 111 commits).** Igual que en la auditoría original, no se modificó ningún archivo de código durante esta actualización: se trabajó sobre un worktree de solo lectura.
> Estado del repo: rama `main`, 111 commits, working tree limpio.
> Alcance: `backend/` (.NET 8 + PostgreSQL) y `frontend/` (Next.js 16). **No** incluye la landing institucional (repo aparte).

**Cómo leer este documento.** Cada sección responde tres preguntas: *qué existe*, *cómo funciona* y *por qué*. El "por qué" sale de los README del repo y de los comentarios del código, que en este proyecto son inusualmente densos y explican decisiones, no mecánica. Donde no encontré razón documentada, lo marco explícitamente como **[sin razón documentada]**. Donde el código y la documentación se contradicen, lo marco como **⚠ inconsistencia** y lo repito consolidado en la §15. Esta actualización conserva esa convención y suma una cuarta marca para lo que cambió desde julio: **✅ resuelto**, **⚠ cambió** o, cuando el hallazgo sigue exactamente igual, el semáforo de severidad original.

---

## Tabla de contenidos

1. [Visión general](#1--visión-general)
2. [Backend: arquitectura general](#2--backend-arquitectura-general)
3. [Backend: módulo por módulo](#3--backend-módulo-por-módulo)
4. [Backend: modelo de dominio](#4--backend-modelo-de-dominio)
5. [Backend: flujos de negocio](#5--backend-flujos-de-negocio)
6. [Backend: base de datos](#6--backend-base-de-datos)
7. [Frontend: arquitectura general](#7--frontend-arquitectura-general)
8. [Frontend: capa lib/](#8--frontend-capa-lib)
9. [Frontend: páginas y rutas](#9--frontend-páginas-y-rutas)
10. [Frontend: componentes](#10--frontend-componentes)
11. [Funcionalidades por rol](#11--funcionalidades-por-rol)
12. [Qué falta por hacer](#12--qué-falta-por-hacer)
13. [Decisiones arquitectónicas clave](#13--decisiones-arquitectónicas-clave)
14. [Métricas del proyecto](#14--métricas-del-proyecto)
15. [Hallazgos de la auditoría](#15--hallazgos-de-la-auditoría)

---

## 1 — Visión general

### 1.1 Qué es LEX

LEX es un marketplace universitario del NEA (Nordeste Argentino) que conecta **estudiantes universitarios verificados** con **clientes** (PyMEs, agencias, particulares). Su diferencial frente a un marketplace de freelance genérico no es el matching sino la **verificación institucional**: un estudiante solo puede ofrecer un servicio si tiene una carrera vinculada y verificada, esa carrera está habilitada para ese servicio en un catálogo cerrado, y su año cursado alcanza el año mínimo exigido. Sobre eso se apoyan dos mecanismos más: **pagos en escrow** con comisión de plataforma, y **supervisión matriculada obligatoria** en la vertical de Salud.

**Lo que cambió desde julio.** La verificación institucional dejó de ser una promesa sin mecanismo: desde el commit `aca0ce1` ("verificación de estudiantes por Admin") existe una bandeja (`api/admin/verificaciones`, `/panel/admin/verificaciones`) donde un Admin aprueba o rechaza cada vínculo `EstudianteCarrera`, con comprobante (link) opcional al activarse y obligatorio —u observaciones obligatorias— al aprobar. Sigue sin ser el "workflow formal con convenio por facultad" que describe `README_CATALOGO.md`, pero ya es operable: un estudiante real, hoy, puede terminar verificado y publicar (§5.2, §15.2). El sistema sumó además un cuarto módulo, el **Banco de Turnos**, que **no** es una cuarta vertical de `Servicio`/`Trabajo` sino un agregado aparte y sin dinero (§1.2). El prototipo también ganó cobertura de tests (backend con xUnit + Testcontainers, frontend con Playwright) y pasó por un rediseño visual completo de la UI (rama `rediseno/base`, con modo oscuro y un sistema de diseño propio en `components/ds/`); ambos quedan detallados en §14 y en las secciones de frontend.

El sistema sigue en fase de prototipo funcional: el modelo de dominio, la máquina de estados y la contabilidad interna están completos y andando, pero **no hay pasarela de pagos real** (ver §12).

### 1.2 Los tres verticales (más un agregado sin dinero)

| Vertical | Qué es | Catálogo | Turnos | Particularidad |
|---|---|---|---|---|
| **ProyectoCerrado** | Trabajo digital con inicio, entrega y fin (diseño, desarrollo, contenido) | **Cerrado** (`CatalogoServicio`) | No | Único vertical con estado `Entregado` en uso y completado manual del cliente |
| **Clase** | Tutoría o clase, suelta o en paquete de N sesiones | **Libre** (texto: materia + nivel) | Sí | Liberación fraccionada del pago, una fracción por sesión |
| **Salud** | Práctica supervisada por profesional matriculado (odontología, veterinaria) | **Cerrado** + supervisor | Sí (1 turno) | Paciente Humano/Animal + consentimiento firmado obligatorio |

La asimetría del catálogo es deliberada y está documentada en `README_CATALOGO.md`: PC y Salud tocan incumbencias profesionales que requieren aval institucional, mientras que "doy apoyo de análisis matemático" no necesita que una facultad apruebe la redacción.

**Banco de Turnos — nuevo desde la auditoría original, y deliberadamente no es un cuarto vertical.** Un estudiante de una carrera con práctica clínica obligatoria publica la necesidad de un paciente para una **materia** (no un servicio del catálogo), y una persona se inscribe **sin costo**. El sistema registra la comparecencia con una constancia verificable por código público (`README_PRACTICAS.md`). Está deliberadamente aislado del escrow: sus services no inyectan `IPagoService`, `ITrabajoService`, `ITurnoService` ni `ISesionService`, y ninguna tabla nueva (`materia`, `practica_clinica`, `inscripcion_practica`, `constancia_practica`) tiene FK hacia `Pago`, `Trabajo`, `Turno` o `Sesion`. La razón documentada: no tiene sentido comercial (es gratuito) y reusar la máquina de estados de `Trabajo` habría heredado sus transiciones de disputa y reembolso.

### 1.3 Modelo de negocio

Escrow interno con take rate configurable (default **10%**, `Lex:PorcentajeComision`). Sin cambios de fondo desde julio.

```
Cliente paga $10.000
       │
       ├─► Pago(Retenido) + MovimientoPago(Retencion, $10.000)
       │
       │   ... el trabajo transcurre ...
       │
       └─► al completarse:
             MovimientoPago(LiberacionEstudiante, $9.000)
             MovimientoPago(ComisionLex,          $1.000)
             Pago(Liberado)
```

Tres propiedades del modelo que importan, igual que en julio:

- **El porcentaje se snapshotea al contratar** (`pago.porcentaje_comision_lex`). Cambiar el take rate no reescribe contratos ya firmados.
- **El libro de movimientos es la fuente de verdad**, no un contador. El remanente a liberar se calcula sumando asientos (`PagoService.RemanenteAsync`), lo que permite liberación fraccionada sin descuadres.
- **No hay cobro real.** Es contabilidad interna que refleja la intención de pago. Mercado Pago no está integrado (§12); no encontré ninguna referencia a Mercado Pago ni a ningún otro proveedor de pagos en el código actual.

**Dos refuerzos nuevos sobre ese mismo modelo:**
- **Reembolso parcial correcto** (commit `43cf760`): `ReembolsarPagoAsync` ahora devuelve el **remanente** calculado por `RemanenteAsync`, no `MontoTotal`. Un pago `ParcialmenteLiberado` ya es reembolsable sin devolver de más lo que el estudiante ya cobró (§15.1 lo marcaba como riesgo pendiente; está resuelto).
- **Concurrencia optimista sobre `Pago` y `Trabajo`** (migración `ConcurrenciaOptimistaXmin`): dos escrituras simultáneas sobre el mismo registro ahora chocan contra la columna de sistema `xmin` de Postgres y responden **409**, en vez de pisarse una a la otra en silencio. Detalle en §13.

### 1.4 Stack técnico

| Capa | Tecnología | Versión / nota |
|---|---|---|
| Backend | .NET 8, ASP.NET Core Web API | `net8.0`, nullable + implicit usings |
| ORM | EF Core 8 + Npgsql | TPT, 9 migrations, `HasConversion<string>()` |
| Base de datos | PostgreSQL en Supabase | **Session pooler, puerto 5432** |
| Auth backend | JWT Bearer + BCrypt.Net-Next | roles en claims, validación completa |
| Docs API | Swashbuckle (Swagger) | solo en `Development`, con botón Authorize |
| Tests backend | xUnit + Testcontainers (`postgres:16` efímero) | `tests/Lex.Api.Tests`, 54 tests, CI en `backend-tests.yml` |
| Frontend | Next.js 16.2.9, React 19.2.4 | App Router |
| Tipos / estilo | TypeScript 5 (`strict`), Tailwind CSS 4 | sin `tailwind.config.ts`; modo oscuro activado (`prefers-color-scheme` + toggle) |
| Dependencias de producción del front | **date-fns ^4.4.0** + next/react/react-dom | ver §13 |
| Tests frontend | Playwright (`@playwright/test`) + axe-core | smoke contra mock server, smoke contra backend real, regresión visual con snapshots; **no corre en CI** (§14, §12) |
| Deploy | Render (backend en Docker), Vercel (frontend), Cloudflare (DNS) | `backend/Dockerfile` presente |
| CI | GitHub Actions | `.github/workflows/backend-tests.yml`: tests de integración del backend contra Postgres real en cada push/PR a `main` que toque `backend/` o `tests/`. Sin workflow de frontend (lint/build/e2e) |

### 1.5 Estructura del monorepo

```
Lex/
├── CLAUDE.md                    contexto para agentes + estado del proyecto
├── README_CATALOGO.md           modelo de catálogo cerrado y validación institucional
├── README_ESTADOS_TRABAJO.md    state machine + permisos + efectos por transición
├── README_PAGOS.md              escrow, movimientos, liberación fraccionada
├── README_TURNOS.md             disponibilidad, turnos, sesiones, zona horaria
├── README_PRACTICAS.md          Banco de Turnos: prácticas, inscripciones, constancias
├── SMOKE_PRACTICAS.md           guion de prueba manual del Banco de Turnos
├── lex_schema.sql               esquema SQL de referencia (NO lo consume EF; ⚠ desalineado, §15.8)
├── estructura.txt               dump de árbol, 26.466 líneas (artefacto de trabajo)
├── .github/workflows/           backend-tests.yml (único workflow)
├── backend/
│   ├── Lex.Api.csproj · Lex.sln · Program.cs · Dockerfile
│   ├── Common/          AppExceptions (ahora con ConflictException/409), ExceptionHandlingMiddleware, HorarioArgentina, LexOptions
│   ├── Data/            AppDbContext, DbSeeder, ConsentimientoTemplate
│   ├── Domain/          Entities/ (38 archivos) + Enums/Enums.cs (18 enums)
│   ├── Features/        27 controllers organizados por dominio (§2.2), incluida Admin/Verificación y el Banco de Turnos (Materias, Practicas)
│   └── Migrations/      9 migraciones EF Core
├── tests/
│   └── Lex.Api.Tests/    proyecto de tests de integración (xUnit + Testcontainers), fuera de `backend/`
└── frontend/
    ├── app/             App Router: 23 páginas + error/loading/not-found
    ├── components/      70 componentes, incluido un sistema de diseño en `ds/`
    ├── contexts/         AuthContext + MenuContext (estado del cajón de navegación)
    ├── lib/              24 archivos: cliente HTTP + un dominio por archivo
    ├── e2e/              Playwright: fixtures, mock server, smoke y regresión visual
    └── AGENTS.md         "This is NOT the Next.js you know"
```

---

## 2 — Backend: arquitectura general

### 2.1 Filosofía: Feature Folders, no capas técnicas

El backend está organizado **por dominio, no por tipo de archivo**. No hay `Controllers/`, `Services/`, `DTOs/` a nivel raíz: cada feature agrupa su controller, su service, su interfaz y sus DTOs en una sola carpeta.

```
Features/Pagos/
├── PagoController.cs      endpoints HTTP
├── IPagoService.cs        contrato
├── PagoService.cs         negocio
└── PagoDtos.cs            records de request/response
```

**Por qué:** pragmatismo sobre pureza arquitectónica. Un cambio de negocio toca un directorio, no cinco. Para un equipo chico en fase de refactor rápido, la navegabilidad gana. El costo aceptado es que no hay una capa de dominio aislada de EF: las entidades son POCOs mapeados y los services hablan `AppDbContext` directo.

### 2.2 Mapa de features

```
Features/
├── Auth/                  registro y login
├── Perfil/                identidad, activación de estudiante (con comprobante), portafolio
├── Catalogo/              carreras, servicios permitidos, supervisores
├── Servicios/
│   ├── Shared/            listado y detalle público unificado + validador de publicación
│   ├── ProyectoCerrado/   CRUD de la vertical
│   ├── Clase/             CRUD de la vertical
│   └── Salud/             CRUD de la vertical
├── Trabajos/
│   ├── Shared/            máquina de estados + consultas + AgendadorDeTurnos
│   ├── ProyectoCerrado/   contratación de la vertical
│   ├── Clase/             contratación con slots
│   └── Salud/             contratación con paciente + endpoint de consentimiento
├── Pagos/                 escrow, movimientos, panel de ingresos
├── Turnos/                slots, cancelación, validador compartido
├── Sesiones/              marcado con liberación fraccionada
├── Disponibilidad/        CRUD de bloques semanales
├── Pacientes/             alta y listado (Humano/Animal)
├── Estudiantes/           portafolio público
├── Resenas/                reputación
├── Admin/                 panel de ingresos, resolución de disputas, bandeja de verificación
├── Facultad/              cuentas de facultad (rol AdminFacultad)
├── Practicas/             Banco de Turnos: publicación, inscripción, asistencia, constancias
├── Materias/              eje académico del Banco de Turnos (carrera + año mínimo)
├── Diagnosticos/          clases de diagnóstico: cupo, espera, confirmación, asistencia (ODO-02); resultado y derivación (ODO-03)
├── Demo/                  seeder por endpoint
├── Solicitudes/           ⏸ PAUSADO
└── Postulaciones/         ⏸ PAUSADO
```

**No existe una feature `Agencia`.** El rol existe en el sistema de identidad y hay una entidad `PerfilAgencia`, pero no hay controller, service ni endpoints. Es un placeholder de modelo, sin cambios desde la auditoría original (§3.17).

**Novedad desde la auditoría original:** `Admin/` se partió en dos controllers (`AdminController` para ingresos y disputas, `VerificacionController` para la bandeja de verificación) porque uno depende del escrow (`IPagoService`) y el otro no tiene por qué compartirlo. Y se sumó el agregado completo **Banco de Turnos** (`Practicas/` + `Materias/`), deliberadamente por fuera del patrón `Shared/` + verticales que usan Servicios y Trabajos: no es una cuarta vertical de `Servicio`/`Trabajo`, es un circuito sin dinero (ver §3.17-bis y `README_PRACTICAS.md`).

### 2.3 Patrón por vertical: `Shared/` + tres carpetas

Servicios y Trabajos usan la misma estructura: una carpeta `Shared/` con lo transversal y una carpeta por vertical con lo específico.

- **`Shared/` contiene lo que no depende de la vertical.** En Servicios: el listado y detalle público (que devuelven las tres verticales juntas) y el `ServicioPublicacionValidator`. En Trabajos: la máquina de estados completa, las consultas unificadas, el `AgendadorDeTurnos` y el `TrabajoMapping`.
- **Cada vertical contiene su escritura.** `POST/PUT/DELETE /api/servicios/{vertical}` y `POST /api/trabajos/{vertical}`.

**Por qué la lectura es compartida y la escritura no:** un cliente navegando el catálogo quiere ver las tres verticales mezcladas y filtrar; un estudiante publicando un servicio de Salud necesita validaciones que no existen en Clase (supervisor matriculado, año mínimo). Unificar la escritura habría producido un DTO con la unión de todos los campos y validaciones condicionales por tipo.

**El Banco de Turnos reutiliza, no copia, este validador.** `PracticaService` llama a `ServicioPublicacionValidator.ValidarEstudianteAsync` tal cual para exigir rol Estudiante activo + carrera verificada, y le suma su propio chequeo contra `Materia` (activa, de esa carrera, año mínimo). Es la misma pieza compartida descripta en §3.4, con un segundo consumidor.

### 2.4 Convenciones de código

| Convención | Regla | Dónde se aplica |
|---|---|---|
| **PK** | Propiedad C# `Id` → columna `id` | Todas las entidades, sin excepción |
| **FK** | `<Entidad>Id` → `<entidad>_id` | `EstudianteId`, `ClienteId`, `ServicioId`… |
| **PK compuesta** | Las M-a-N usan sus FKs como PK | `UsuarioRol`, `EstudianteCarrera`, `CatalogoServicioCarrera` |
| **Columnas** | snake_case vía `[Column("...")]` (Data Annotations) | En la entidad |
| **Relaciones / TPT / conversiones** | Fluent API | `AppDbContext.OnModelCreating` |
| **Enums nuevos** | `HasConversion<string>()` | Todos los del refactor, incluidos `EstadoPracticaClinica`, `EstadoInscripcionPractica`, `TipoPaciente` en `ConstanciaPractica` |
| **Enums viejos** | Siguen como int | `TipoCliente`, `EstadoVerificacion`, `EstadoSolicitud`, `EstadoPostulacion` |
| **Fechas** | `DateTime.UtcNow` siempre; nunca `Now`/`Today` | Todo el backend |
| **Tipos de fecha** | `timestamp with time zone` | Npgsql exige `Kind = Utc` |
| **Decimales de dinero** | `HasPrecision(12,2)`; el % de comisión `(5,2)` | Pago, Servicio, Trabajo, Movimiento |
| **Concurrencia optimista** | `UseXminAsConcurrencyToken()` sobre la columna de sistema `xmin` de Postgres | `Trabajo`, `Pago` (nuevo, ver §2.6) |

**Sobre el split Data Annotations / Fluent API:** las columnas se declaran junto al campo que describen (se leen sin salir del archivo), pero las relaciones se declaran en un solo lugar donde se ve el grafo completo. Es una división por *dónde ayuda leerlo*, no por capricho.

**Sobre los enums viejos:** documentado en `CLAUDE.md` como deuda técnica consciente. Cambiarlos a string requiere migración con conversión de datos; no se toca sin decisión explícita. `EstadoVerificacion` sigue en esta lista pese a que la bandeja de Admin (§3.15-bis) ya la usa activamente — el enum no cambió de tipo, solo de consumidor.

### 2.5 Manejo de errores

`Common/AppExceptions.cs` define **cinco** excepciones de dominio (antes cuatro), y `ExceptionHandlingMiddleware` las traduce a HTTP:

| Excepción | HTTP | Uso típico |
|---|---|---|
| `BadRequestException` | 400 | Regla de negocio violada, transición inválida |
| `ForbiddenException` | 403 | Autenticado pero sin permiso para *esa* acción |
| `NotFoundException` | 404 | No existe **o no te pertenece** (ver abajo) |
| `ConflictException` | 409 | Choque de concurrencia optimista (otro cambio pisó el mismo registro) — **nuevo** |
| `UnauthorizedAccessException` | 401 | No es una excepción propia de `AppExceptions.cs`: es la excepción estándar de .NET, lanzada por `ClaimsPrincipalExtensions` cuando no se puede determinar el usuario autenticado del JWT. Las credenciales de login inválidas son un caso aparte: `AuthController` atrapa `CredencialesInvalidasException` directamente, sin pasar por este middleware |

> ✅ **Corrección a la premisa de la auditoría original:** el documento de julio llamaba a la fila de 401 `UnauthorizedException`, como si fuera una excepción de dominio más. No existe tal clase en `AppExceptions.cs`; el middleware atrapa el tipo nativo `UnauthorizedAccessException`.

**Novedad: `ConflictException` / 409.** `AppDbContext.SaveChangesAsync` está sobreescrito para atrapar `DbUpdateConcurrencyException` y traducirlo a `ConflictException("Otro cambio se aplicó sobre este registro mientras tanto; recargá y reintentá la operación.")`. Es el único punto del código que la lanza: cualquier service que escriba sobre `Trabajo` o `Pago` (los dos únicos `UseXminAsConcurrencyToken()`) queda cubierto sin repetir el try/catch. Ver §2.6.

**Convención de privacidad — 404 en vez de 403.** En Pagos, Turnos y Sesiones, un recurso ajeno responde **404, igual que uno inexistente**. La razón está comentada en el código: distinguirlos con un 403 filtraría que el recurso existe. Es una decisión de seguridad, no un descuido. El Banco de Turnos adopta la misma convención: un turno de práctica ajeno, o un paciente que no es tuyo al inscribirte, también responden 404.

> ⚠ **Inconsistencia (sin cambios desde la auditoría original):** `TrabajoService.ObtenerDetalleAsync` y `ListarHistorialAsync` lanzan **403** (`ForbiddenException("No participás en este trabajo.")`) para un trabajo ajeno, mientras Pagos/Turnos/Sesiones lanzan 404 para el caso equivalente. `ResenaService.ListarPorTrabajoAsync` también usa 403. La convención documentada no se aplica de forma uniforme (§15.4).

**Otro error de Postgres que el middleware no sabe traducir solo.** `Common/ErroresPostgres.cs` (nuevo) expone `EsViolacionUnica(DbUpdateException, constraint?)`, que lee `PostgresException.SqlState == "23505"` (violación de índice único) con nombre de constraint opcional. El middleware genérico solo conoce 400/403/404/409: una violación de UNIQUE que se escape llegaría como 500. El único consumidor hoy es `InscripcionService`, para el índice único parcial que garantiza un paciente por práctica bajo inscripción concurrente (§3.17-bis) — lo atrapa y lo traduce a 400.

El middleware corre **antes** que Swagger y CORS en el pipeline (`Program.cs:142`, antes de `UseSwagger` en la línea 147 y `UseCors` en la 151), así que cubre todo. Sin cambios respecto a la auditoría original salvo el número de línea.

### 2.6 Concurrencia optimista con `xmin` (nuevo desde la auditoría original)

`Trabajo` y `Pago` usan la columna de sistema `xmin` de Postgres como token de concurrencia (`modelBuilder.Entity<Trabajo>().UseXminAsConcurrencyToken()`, ídem `Pago`). Son las dos entidades donde dos escrituras simultáneas tienen consecuencias de plata: un cliente y un estudiante resolviendo el mismo trabajo a la vez, o dos liberaciones de pago superpuestas.

- **No agrega columna propia ni pide migración de schema que toque datos.** `xmin` ya existe en toda tabla de Postgres; la migración `ConcurrenciaOptimistaXmin` es deliberadamente **sin SQL**: solo le dice al modelo de EF que esa columna de sistema existe y es el token de concurrencia.
- **Por qué no el reemplazo moderno `IsRowVersion()`:** el comentario en `AppDbContext.cs` documenta que se probó y se descartó — genera un `AddColumn("xmin", ...)` real, que Postgres rechaza porque `xmin` es una columna de sistema reservada (junto con `cmin`, `xmax`, `cmax`, `ctid`, `tableoid`). `UseXminAsConcurrencyToken()`, aunque marcado obsoleto por EF Core, es el que efectivamente funciona contra Postgres.
- **Efecto:** un choque produce `DbUpdateConcurrencyException`, que `AppDbContext.SaveChangesAsync` traduce a `ConflictException` → **409** (§2.5), en vez de que una escritura pise silenciosamente a la otra.

Documentado también en `README_PAGOS.md`.

---

## 3 — Backend: módulo por módulo

Inventario actualizado: **96 endpoints** en **27 controllers** (eran 74 en 22). De ellos, **9 siguen pausados** (Solicitudes 5, Postulaciones 4, sin cambios) y **1 responde 501 deliberadamente** (`turnos/{id}/confirmar`), dejando **~86 operativos** (antes ~64). El salto se explica casi enteramente por el Banco de Turnos (Practicas + Materias, 15 endpoints) y la bandeja de verificación de Admin (3 endpoints), más la resolución de disputas (1).

### 3.1 Auth — `api/auth`

Respecto a la auditoría original se suma el cambio de contraseña (ODO-01).

- **Propósito:** registro, login y cambio de contraseña. Emite el JWT.
- **Entidades:** `Usuario`, `Rol`, `UsuarioRol`, `PerfilCliente`, `DatosParticular`, `DatosEmpresa`, `PerfilAgencia`.
- **Endpoints:**

| Método | Path | Rol | Descripción |
|---|---|---|---|
| POST | `/api/auth/register` | anónimo | Alta de usuario según `tipoRegistro` |
| POST | `/api/auth/login` | anónimo | Devuelve token + usuario + roles |
| PUT | `/api/auth/password` | autenticado | Cambia la propia contraseña. Body `{ passwordActual, passwordNueva }`. 204; 400 si la actual no es correcta o la nueva es inválida. Los tokens ya emitidos siguen valiendo hasta que vencen |

- **Validaciones:** email único (`EmailYaRegistradoException`), `tipoRegistro` válido (`TipoRegistroInvalidoException`), password hasheada con BCrypt, credenciales inválidas → 401 genérico (`CredencialesInvalidasException`, atrapada directamente en el controller) sin distinguir si el email existe.
- **Notas:** el registro crea el perfil correspondiente al tipo (Particular/Empresa/Agencia) en la misma operación. **No se puede registrar directamente como Estudiante**: se llega vía `POST /api/perfil/activar-estudiante` desde una cuenta de cliente particular (§3.2). Los roles se leen de la DB al loguear, no se infieren. **Tampoco se puede registrar como `AdminFacultad`**: esas cuentas las crea un Admin (§3.15-quinquies).

### 3.2 Perfil — `api/perfil`

- **Propósito:** identidad del usuario autenticado y activación del rol Estudiante.
- **Entidades:** `Usuario`, `UsuarioRol`, `PerfilEstudiante`, `EstudianteCarrera`, `Carrera`.
- **Endpoints:** sin cambios en la forma.

| Método | Path | Rol | Descripción |
|---|---|---|---|
| GET | `/api/perfil/yo` | autenticado | Identidad: roles reales, tipoCliente, esEstudiante, puedeActivarEstudiante, carreras |
| POST | `/api/perfil/activar-estudiante` | autenticado | Agrega rol Estudiante + perfil + vínculo a carrera |

- **Validaciones críticas (sin cambios):**
  - Ya tiene perfil de estudiante → 400.
  - **Una Agencia no puede activarse como estudiante** → 403.
  - **Solo clientes Particulares** pueden hacerlo (una Empresa no) → 403.
  - La carrera debe existir en el catálogo → 400 con puntero al endpoint de carreras.
- **Novedad: `documentoComprobante` en el body.** Campo opcional en `ActivarEstudianteRequest`. Si viene, tiene que parsear como URI absoluta con esquema `http` o `https` (400 si no) — el prototipo no tiene almacenamiento de archivos, así que el comprobante es un link (ej. un PDF de la constancia de alumno regular compartido en Drive), no un upload. Queda en `EstudianteCarrera.DocumentoComprobante`. **Opcional al activar:** un estudiante tiene que poder registrarse y explorar sin trámite previo.
- **Notas:** `GET /api/perfil/yo` es la **fuente de verdad de identidad para el frontend**, que nunca decodifica el JWT. El vínculo `EstudianteCarrera` nace en estado `Pendiente` de verificación (§5.2).

> ✅ **Corrección a la premisa de la auditoría original — el hueco más importante que señalaba está cerrado.** El documento de julio decía: *"No hay endpoint, workflow ni pantalla que pase `EstudianteCarrera.EstadoVerificacion` de `Pendiente` a `Verificado`. Hoy solo lo hace el seeder."* Eso cambió: existe `POST /api/admin/verificaciones/{estudianteId}/{carreraId}/aprobar` (y `/rechazar`), con una bandeja de listado (§3.15-bis). Antes de esta migración (`VerificacionEstudiantes`), **ningún estudiante real podía publicar nada** en todo el sistema — ni servicios, ni prácticas clínicas.

### 3.3 Catalogo — `api/catalogo`

Sin cambios funcionales respecto a la auditoría original.

- **Propósito:** exponer el catálogo cerrado, las carreras y los supervisores matriculados.
- **Entidades:** `Carrera`, `Institucion`, `TipoInstitucion`, `CatalogoServicio`, `CatalogoServicioCarrera`, `ProfesionalSupervisor`.
- **Endpoints:** los cuatro son `[AllowAnonymous]`.

| Método | Path | Descripción |
|---|---|---|
| GET | `/api/catalogo/carreras` | Carreras con su institución |
| GET | `/api/catalogo/servicios-permitidos` | Entradas del catálogo (filtrable por vertical/carrera) |
| GET | `/api/catalogo/servicios-permitidos/{id}` | Detalle con carreras habilitadas y año mínimo |
| GET | `/api/catalogo/supervisores` | Profesionales matriculados disponibles |

- **Notas:** son públicos porque los consume el formulario de publicación **antes** de que el estudiante decida, y el frontend los usa para poblar selectores. El catálogo de *servicios* (CatalogoServicio) sigue siendo de ejemplo: 10 de PC + 10 de Salud sobre **4** carreras de la UNNE (Sistemas, Diseño Gráfico, Odontología, Medicina Veterinaria), **pendiente de validación institucional** (`README_CATALOGO.md`).

> ⚠ **Inconsistencia entre README y estado real de la DB.** `README_CATALOGO.md` sigue listando **Kinesiología** como "carrera candidata a incorporar en próximas etapas" para la vertical Salud. Pero la carrera **"Licenciatura en Kinesiología y Fisiatría"** ya existe en el seed (`DbSeeder.cs`, área "Salud"), agregada junto con el Banco de Turnos para habilitar sus materias de práctica clínica (`README_PRACTICAS.md`). La carrera está sembrada y puede tener `EstudianteCarrera` verificados, pero **no tiene ninguna entrada en `CatalogoServicioCarrera`**: un estudiante de Kinesiología puede publicar una práctica del Banco de Turnos, pero no un `ServicioSalud` del catálogo cerrado. El README de catálogo no refleja que la carrera ya tiene presencia parcial en el sistema.

### 3.4 Servicios / Shared — `api/servicios`

Sin cambios respecto a la auditoría original.

- **Propósito:** catálogo público unificado de las tres verticales + las reglas de publicación compartidas.
- **Endpoints:**

| Método | Path | Rol | Descripción |
|---|---|---|---|
| GET | `/api/servicios` | anónimo | Listado paginado. Filtros: `tipo`, `carrera_id`, `estudiante_id`, `activo`, `page`, `pageSize` (default 12) |
| GET | `/api/servicios/{id}` | anónimo | Detalle con bloque polimórfico `detalle` según vertical |

- **`ServicioPublicacionValidator`** (la pieza clave del catálogo cerrado, 89 líneas). Dos métodos:
  - `ValidarEstudianteAsync`: rol Estudiante activo + perfil existente + **al menos una carrera VERIFICADA**. Devuelve un `EstudianteHabilitado(EstudianteId, AnioCursado, CarrerasVerificadas)`.
  - `ValidarCatalogoAsync`: la entrada existe y está activa + es de la vertical esperada + está habilitada para alguna carrera verificada del estudiante + el año cursado alcanza el mínimo.
- **Nota de diseño:** cuando un servicio está habilitado para varias carreras del mismo estudiante, se toma el **mínimo** de los años exigidos (`habilitaciones.Min(h => h.AnioMinimo)`). Alcanza con cumplir el requisito de una de sus carreras.
- **Integraciones:** consumido por los tres services de vertical **y, desde el Banco de Turnos, por `PracticaService`** para el mismo chequeo de carrera verificada (§3.17-bis). Vive en `Shared/` para no triplicar la validación.

### 3.5 Servicios / ProyectoCerrado — `api/servicios/proyecto-cerrado`

Sin cambios.

- **Entidades:** `ServicioProyectoCerrado` (TPT sobre `Servicio`), `CatalogoServicio`.
- **Endpoints:** POST · PUT `{id}` · DELETE `{id}` (rol Estudiante) · GET `{id}` (anónimo).
- **Validaciones:** las cinco del validador compartido (catálogo cerrado, `TipoServicio.ProyectoCerrado`).
- **Campos propios:** `plazo_entrega_dias`, `revisiones_incluidas`, `formato_entrega` (Archivos/Link/Ambos).
- **Notas:** DELETE es **baja lógica** (`activo = false`), no borrado físico: un servicio con trabajos contratados no puede desaparecer sin romper la evidencia.

### 3.6 Servicios / Clase — `api/servicios/clase`

Sin cambios.

- **Endpoints:** POST · PUT `{id}` · DELETE `{id}` (Estudiante) · GET `{id}` (anónimo).
- **Validaciones:** **solo** `ValidarEstudianteAsync`. No pasa por `ValidarCatalogoAsync` — es la vertical de catálogo libre.
- **Campos propios:** `materia` (texto libre), `nivel`, `modalidad`, `duracion_minutos_sesion`, `es_paquete`, `cantidad_sesiones_paquete`.
- **Notas:** `duracion_minutos_sesion` alimenta el cálculo de slots (§3.10) y `cantidad_sesiones_paquete` fija cuántos turnos exige la contratación (§5.4). **No confundir con la entidad `Materia` del Banco de Turnos** (§4, nueva): este campo es texto libre sin FK, mientras que `Materia` es una entidad propia del módulo de prácticas con su propio catálogo por carrera.

### 3.7 Servicios / Salud — `api/servicios/salud`

Sin cambios.

- **Endpoints:** POST · PUT `{id}` · DELETE `{id}` (Estudiante) · GET `{id}` (anónimo).
- **Validaciones:** las cinco del validador + `TipoServicio.Salud` + **supervisor matriculado obligatorio** (`supervisor_id`, FK a `ProfesionalSupervisor`).
- **Campos propios:** `catalogo_servicio_id`, `supervisor_id`, `modalidad` (Domicilio/Consultorio/Ambas), `duracion_minutos_sesion`.
- **Notas:** el supervisor **lo elige el estudiante al publicar**, no se tipea al aceptar un trabajo. Su nombre y matrícula se snapshotean en el trabajo al contratar (§4.5).

### 3.8 Trabajos / Shared — `api/trabajos`

El módulo más grande: **8 endpoints propios** (el admin agrega un noveno fuera de este controller, ver abajo) y la máquina de estados completa.

| Método | Path | Rol | Descripción |
|---|---|---|---|
| POST | `/{id}/aceptar` | estudiante | Pendiente → Aceptado |
| POST | `/{id}/iniciar` | estudiante | Aceptado → EnCurso (Salud exige consentimiento) |
| POST | `/{id}/entregar` | estudiante | EnCurso → Entregado |
| POST | `/{id}/completar` | cliente | Entregado o Disputa → Completado (bloqueado por sesiones en Clase/Salud salvo viniendo de Disputa) |
| POST | `/{id}/cancelar` | ambos | → Cancelado + reembolso del remanente |
| POST | `/{id}/disputar` | ambos | → Disputa (motivo obligatorio) |
| GET | `/` | autenticado | Listado con filtros `tipo`, `estado`, `cliente_id`, `estudiante_id` — **ver novedad abajo** |
| GET | `/mios` | autenticado | Trabajos donde participo |
| GET | `/{id}` | partes | Detalle con bloque polimórfico |
| GET | `/{id}/historial` | partes | Trazabilidad de transiciones |

> ✅ **Novedad: `GET /api/trabajos` ahora filtra por usuario.** La auditoría original no señalaba esto como pendiente, pero el comportamiento cambió: el endpoint ahora distingue `User.IsInRole("Admin")`. Un Admin ve todo y puede usar `cliente_id`/`estudiante_id` para acotar. **Cualquier otro usuario autenticado solo ve los trabajos donde participa** (`t.ClienteId == usuarioId || t.EstudianteId == usuarioId`), y los parámetros `cliente_id`/`estudiante_id` que mande en la query **se ignoran silenciosamente** — antes, sin este filtro, un usuario común podía potencialmente listar trabajos ajenos pasando el `clienteId`/`estudianteId` de otra persona.

- **Integraciones:** `TrabajoService` consume `IPagoService` para resolver el escrow en cada transición. El orden importa y está comentado: **el efecto sobre el pago se aplica antes del `SaveChanges` del llamador**, para que el estado del trabajo y el del pago se commiteen juntos o ninguno.
- **Validaciones críticas (sin cambios):**
  1. La transición debe existir en la state machine → si no, 400.
  2. El actor debe ser la parte autorizada para esa transición → si no, 403.
  3. Salud: `Aceptado → EnCurso` exige `ConsentimientoId != null` → si no, 400.
  4. Clase y Salud: `→ Completado` está **bloqueado** salvo que se venga de `Disputa` → 400 con puntero a `/api/sesiones/{id}/realizar`.
- **`CompletarPorSesionesAsync`:** sin cambios. Método aparte que **no pasa por la state machine**. Cierra un trabajo de Clase/Salud cuyo escrow ya se liberó sesión a sesión, con `pagoYaResuelto: true` para no volver a tocar el pago. Lo invocan `SesionService` y `TurnoService`, nunca un endpoint.
- **Efecto secundario:** al completar, `PerfilEstudiante.CantidadTrabajos += 1`.
- **Novedad: liberación de turnos pendientes al cancelar o completar.** `AplicarTransicionAsync` llama a `LiberarTurnosPendientesAsync(trabajo.Id)` en toda transición hacia `Cancelado` o `Completado`. Cancela las sesiones en estado `Pendiente` del trabajo y sus turnos `Reservado`/`Confirmado` asociados, devolviendo esos horarios a la agenda del estudiante. Sin esto, un trabajo cancelado o completado (vía `completar`, o vía `ResolverDisputaAsync` a favor del estudiante con sesiones del paquete todavía sin dar) dejaba turnos vivos bloqueando una agenda para un trabajo que ya cerró. Opera directo sobre el `DbContext` (no vía `ITurnoService`) para evitar una dependencia circular, porque `TurnoService` depende de `ITrabajoService`. Es un no-op en el cierre normal (última sesión marcada, o ProyectoCerrado sin sesiones), porque ahí no quedan sesiones `Pendiente`.
- **Novedad: resolución de disputas por un Admin**, fuera de este controller (vive en `AdminController`, §3.16-bis): `POST /api/admin/trabajos/{id}/resolver-disputa`. Es la única transición que **no pasa por `PartesAutorizadas`/`ParteDe`**: el Admin no es parte del trabajo. A favor del cliente lleva el trabajo a `Cancelado` (reembolsa el remanente retenido); a favor del estudiante, a `Completado` (libera el remanente). **No revierte fracciones ya liberadas antes de la disputa** — limitación conocida, documentada también en `README_PAGOS.md` (queda para un futuro `TipoMovimientoPago.Ajuste`).

### 3.9 Trabajos por vertical

Sin cambios respecto a la auditoría original.

| Vertical | Endpoints | Body de contratación |
|---|---|---|
| ProyectoCerrado | POST `/api/trabajos/proyecto-cerrado` (Cliente) · GET `{id}` | `{ servicioId, notasCliente? }` |
| Clase | POST `/api/trabajos/clase` (Cliente) · GET `{id}` | `{ servicioId, slotsElegidos: [UTC], notasCliente? }` |
| Salud | POST `/api/trabajos/salud` (Cliente) · POST `{id}/consentimiento` (Cliente) · GET `{id}` | `{ servicioId, pacienteId, slotElegido: UTC, notasCliente? }` |

- **`AgendadorDeTurnos`** (`Trabajos/Shared/`, ~50 líneas): pieza compartida por Clase y Salud que crea los N turnos y las N sesiones dentro de la transacción de contratación.
- **Notas:** en Salud, `slotElegido` es **un valor, no una lista** — una práctica es siempre una sesión. Reservar el turno **no reemplaza al consentimiento**: el trabajo no puede pasar a EnCurso hasta que se firme.

### 3.10 Turnos — `api/turnos`

Sin cambios funcionales respecto a la auditoría original; se confirmó cada afirmación contra `TurnoService` y `README_TURNOS.md`.

- **Propósito:** agenda concreta. Slots disponibles, consulta y cancelación.
- **Entidades:** `Turno`, `Sesion`, `DisponibilidadEstudiante`, `Trabajo`.
- **Endpoints:**

| Método | Path | Rol | Descripción |
|---|---|---|---|
| GET | `/mios` | autenticado | Turnos donde participo. Filtros `estado`, `desde`, `hasta` (fechas AR) |
| GET | `/{id}` | partes | Detalle con su sesión asociada |
| GET | `/disponibles/estudiante/{id}` | **anónimo** | Slots libres. Params `desde`, `hasta`, `duracion_minutos` (default 60) |
| POST | `/{id}/cancelar` | partes | Cancela turno futuro. Body opcional `{ motivo }` |
| POST | `/{id}/confirmar` | — | **501 Not Implemented**, oculto en Swagger (los turnos ya nacen Confirmados; reservado por si aparece un flujo de confirmación explícita) |

- **Cálculo de slots — el algoritmo más interesante del backend, sin cambios.** Los slots **no existen como entidad**: se calculan al vuelo con **2 queries fijas** (bloques activos + turnos que ocupan la ventana) y el resto es aritmética en memoria. El número de días del rango no multiplica los viajes a la DB. Rango topeado en **62 días**.
  - Se cuenta en **minutos desde medianoche** en vez de sumar sobre `TimeOnly`, porque un bloque que llega a las 23:00 con slots de 60' daría la vuelta al reloj.
  - Se descarta todo slot que ya empezó (`inicio < ahora`); no hay anticipación mínima más allá de eso.
  - Se descarta el que solapa con un turno tomado: `o.Inicio < fin && inicio < o.Fin`.
  - El margen de un día hacia atrás en la query atrapa el turno que arranca antes de la ventana y termina adentro.
- **`EstadosDeAgenda.Ocupan`**: **una sola regla** compartida por el cálculo de slots y la validación de reservas. Ocupan **Reservado, Confirmado y Realizado**; Cancelado y Ausente devuelven el hueco. Si difirieran, el sistema ofrecería un horario que después rechaza. `Realizado` ocupa aunque suene a pasado, porque una sesión se puede marcar antes de la hora del turno.
- **Cancelación en cascada** (`DescontarSesionDelTrabajoAsync`), la lógica más sutil:
  - Turno → Cancelado, sesión → Cancelada.
  - Si no es `TrabajoClase` (o sea, Salud): **se cancela el trabajo entero**, porque no hay contador que descontar.
  - Si es Clase: `CantidadSesionesTotales -= 1`. Si llega a 0 → se cancela el trabajo (delegando en la state machine, para que quede en el historial y el reembolso salga por el mismo camino).
  - **Si las sesiones que quedan ya se dieron** (2 de 4 dadas, las otras 2 canceladas) → el paquete pasa a ser de 2 y está cumplido: se libera el remanente y se completa. Sin esto el pago quedaría clavado en `ParcialmenteLiberado` para siempre.
  - **El pago no se ajusta al cancelar**: el reparto se recalcula al liberar, dividiendo por el `CantidadSesionesTotales` vigente.
- **Reforzado por la cancelación de trabajos (§3.8):** la liberación de turnos ahora corre en ambos sentidos — cancelar un turno puntual puede cancelar el trabajo (como siempre), y cancelar (o completar) un trabajo directamente también libera sus turnos/sesiones pendientes, sin pasar por este endpoint.

### 3.11 Sesiones — `api/trabajos/{trabajoId}/sesiones` + `api/sesiones`

Sin cambios funcionales.

- **Endpoints:**

| Método | Path | Rol | Descripción |
|---|---|---|---|
| GET | `/api/trabajos/{trabajoId}/sesiones` | partes | Sesiones en orden de paquete (`numero_sesion`) |
| POST | `/api/sesiones/{id}/realizar` | **Estudiante** | Marca cumplida + libera fracción |
| POST | `/api/sesiones/{id}/no-asistio` | **Estudiante** | El cliente no vino. **Libera igual** |

- **Por qué solo el estudiante:** marcar libera plata, y es él quien declara que dio la clase o la práctica.
- **Por qué NoAsistio también cobra:** el estudiante bloqueó el horario y puso su tiempo. La única diferencia con Realizada es cómo queda registrada.
- **Todo en una transacción explícita** (`BeginTransactionAsync`): sesión + turno + contador del trabajo + asientos del escrow. Una sesión marcada sin su liberación (o al revés) deja al estudiante sin cobrar o cobrando dos veces.
- **Avance automático del trabajo:**
  - Primera sesión con el trabajo en `Aceptado` → se delega en `ITrabajoService.IniciarAsync`, **respetando la state machine**. En Salud, iniciar sin consentimiento falla ahí y **la sesión no se marca** (rollback completo). Es el mecanismo que hace que la regla del consentimiento de Salud no se pueda esquivar por la vía de las sesiones.
  - Última sesión → `CompletarPorSesionesAsync` + `Pago(Liberado)`.
- **Notas:** un trabajo en `Pendiente` no admite marcar sesiones. Marcar una sesión ya marcada → 400. El orden de listado es el del paquete (1..N), no cronológico, para que un turno reagendado no reordene la lista.

### 3.12 Pagos — `api/pagos`

- **Endpoints:** sin cambios. GET `/mios` (filtros `estado`, `tipo_trabajo`) · GET `/{id}` · GET `/{id}/movimientos`. Todos autenticados, todos con la convención 404.
- **API interna** (consumida por Trabajos, Turnos, Sesiones y, desde el Admin, por la resolución de disputas — no expuesta por HTTP):
  - `CrearPagoParaTrabajo(trabajo)` — referencia el trabajo **por navegación**, no por Id, porque al contratar el trabajo todavía no tiene Id: ambos se insertan en el mismo `SaveChanges` y EF resuelve la FK.
  - `LiberarPagoTotalAsync(idTrabajo)` — libera **el remanente**, no el total.
  - `LiberarFraccionPagoPorSesionAsync(idTrabajo, totales, esUltima)`.
  - `ReembolsarPagoAsync` / `MarcarEnDisputaAsync`.
- **Guardas por estado — ⚠ cambió una de las tres respecto a la auditoría original:**
  - Liberables: `Retenido`, `EnDisputa`, `ParcialmenteLiberado`. Sin cambios.
  - Disputables: `Retenido`, `ParcialmenteLiberado`. Sin cambios.
  - **Reembolsables: `Retenido`, `EnDisputa`, `ParcialmenteLiberado`.**

> ✅ **Corrección a la premisa de la auditoría original.** El documento de julio afirmaba: *"`ParcialmenteLiberado` queda afuera [de los reembolsables] a propósito: reembolsar devuelve el total, y si ya se pagaron fracciones eso devolvería de más."* Eso ya **no es así**. `ReembolsarPagoAsync` fue reescrito para operar sobre el **remanente** calculado desde el libro (`RemanenteAsync`), exactamente con el mismo mecanismo que `LiberarPagoTotalAsync`: suma los asientos `LiberacionEstudiante`/`ComisionLex` ya persistidos y los pendientes en el `ChangeTracker`, y reembolsa `MontoTotal − liberado`. Por eso `ParcialmenteLiberado` es reembolsable: un paquete a medio liberar devuelve solo lo que **no** se pagó, no el total. El comentario del código lo dice explícito: *"Reembolsar devuelve el remanente retenido (no el total): lo ya liberado al estudiante/comisión no se toca. Por eso `ParcialmenteLiberado` también es reembolsable."* Esto es consistente con `README_PAGOS.md` (que ya documenta el cambio) y con `README_ESTADOS_TRABAJO.md`. **Limitación que sigue vigente:** ni reembolsar ni liberar revierten fracciones **ya liberadas antes** del evento — eso requeriría un asiento de tipo `Ajuste` (pendiente de interfaz de admin), relevante sobre todo para `ResolverDisputaAsync` a favor del cliente.
- **Ajuste de la última fracción:** sin cambios. La última sesión **no divide, paga el remanente** calculado desde el libro. Ejemplo real (paquete de 7 a $1.000, 10%): 6 × $128,57 + **$128,58** = $900,00 exacto; 6 × $14,29 + **$14,26** = $100,00 exacto.
- **`RemanenteAsync` y el ChangeTracker:** sin cambios, y ahora es el corazón de *dos* operaciones (liberar y reembolsar) en vez de una. El remanente suma los asientos ya persistidos **más los que están en el `DbContext` sin guardar** (`ChangeTracker.Entries<MovimientoPago>()` en estado `Added`). Sin esto, dos operaciones de escrow en la misma unidad de trabajo se pisarían.
- **Ninguna operación de escrow llama a `SaveChanges`.** El llamador cierra la unidad de trabajo. Es lo que permite que trabajo + pago + sesión + turno commiteen atómicamente.
- **Novedad: concurrencia optimista.** `Pago` usa `xmin` como token de concurrencia (§2.6). Dos resoluciones concurrentes sobre el mismo pago (ej. el cliente completando y el admin resolviendo una disputa casi al mismo tiempo) producen un 409 en vez de que una pise a la otra.

### 3.13 Disponibilidad — `api/disponibilidad`

Sin cambios.

- **Endpoints:** GET `/mia` · POST · PUT `{id}` · DELETE `{id}` (rol Estudiante a nivel clase) · GET `/estudiante/{id}` (anónimo).
- **Validaciones:** `HoraInicio < HoraFin` (en el service, sin CHECK en DB); **no se permiten bloques superpuestos** el mismo día para el mismo estudiante — los extremos que se tocan (14:00-18:00 + 18:00-20:00) **no** cuentan como superposición.
- **Notas:**
  - La disponibilidad es **global, no por servicio**: la duración del turno la define el servicio contratado, no el bloque.
  - Baja **lógica** (`activo = false`). Desactivar un bloque **no toca los turnos ya reservados**: solo impide reservar nuevos.
  - `DiaSemana` se persiste como string, así que **el ordenamiento de la semana se hace en C#, no en SQL**.

### 3.14 Pacientes — `api/pacientes`

Sin cambios. La brecha señalada por la auditoría original sigue abierta.

- **Endpoints:** POST · GET · GET `{id}` — **todos rol Cliente**.
- **Entidades:** `Paciente` (Humano/Animal en la misma tabla, discriminado por `tipo` string).
- **Notas:** **sigue sin haber PUT ni DELETE.** Un paciente se crea y se lista, no se edita ni se da de baja. Es una brecha real del backend que bloquea la funcionalidad equivalente en el frontend, y que ahora también limita al Banco de Turnos: un paciente inscripto en una práctica no se puede corregir si se cargó mal (§12).

### 3.15 Estudiantes — `api/estudiantes` · Resenas · Admin · Demo · Materias (nuevo)

**Estudiantes** — 1 endpoint, sin cambios: `GET /{id}/portafolio` (anónimo). Perfil público con carreras, sello de verificación, stats y servicios activos.

**Resenas** — 3 endpoints, sin cambios (rutas cruzadas, sin `[Route]` de clase): POST `/api/trabajos/{id}/resenas` · GET `/api/usuarios/{id}/resenas` (anónimo) · GET `/api/trabajos/{id}/resenas`. Reglas: puntaje 1–5 obligatorio, **solo trabajos Completados**, solo las partes, **una reseña por autor y trabajo** (UNIQUE `(trabajo_id, autor_usuario_id)`).

**Admin** — ahora **2 controllers, 5 endpoints** (antes 1 endpoint): `AdminController` (`GET /api/admin/ingresos`, `POST /api/admin/trabajos/{id}/resolver-disputa`) y `VerificacionController` (3 endpoints, ver §3.15-bis). Se separaron porque uno depende del escrow (`IPagoService`/`ITrabajoService`) y la verificación institucional no tiene por qué compartirlo.

**Demo** — 2 endpoints, sin cambios de forma (rol Admin): POST `/seed` y `/reset`. `DemoService` creció de 888 a **914 líneas**: ahora también siembra y limpia datos del Banco de Turnos. `reset` borra las prácticas de estudiantes demo enteras; de una práctica de un estudiante **real** con una inscripción demo, borra solo esa inscripción (si la práctica estaba `Cubierta` por ella, vuelve a `Publicada`), y conserva la constancia si existía, por ser snapshot.

#### 3.15-bis Admin / VerificacionController — bandeja de verificación institucional (nuevo)

`api/admin/verificaciones`, rol Admin, 3 endpoints:

| Método | Path | Descripción |
|---|---|---|
| GET | `/pendientes` | Vínculos `estudiante_carrera` en `Pendiente`, más viejos primero (por fecha de registro del usuario), con estudiante, carrera, institución, año cursado y comprobante |
| POST | `/{estudianteId}/{carreraId}/aprobar` | Desde `Pendiente` **o `Rechazado`**. Body `{ observaciones? }` |
| POST | `/{estudianteId}/{carreraId}/rechazar` | Solo desde `Pendiente`. Body `{ motivo }` obligatorio |

- **La ruta usa la clave compuesta** porque `estudiante_carrera` no tiene `Id` propio.
- **Aprobar desde `Rechazado`** es deliberado: el rechazo típico es una constancia ilegible, y la persona tiene que poder ser aprobada al reenviarla.
- **Aprobar exige evidencia: comprobante cargado U observaciones del admin.** Si `vinculo.DocumentoComprobante` está vacío y `observaciones` también, el endpoint responde **400** con un mensaje que explica qué falta y qué hacer (dejar escrito cómo se verificó, ej. "constancia en papel vista en la cátedra"). Sin esto, aprobar sería un sello de goma.
- Se registra **quién resolvió** (`VerificadoPorUsuarioId`) y **cuándo** (`FechaVerificacion`, que significa "última resolución", no "primera").
- Al aprobar, se limpia `MotivoRechazo` (un vínculo verificado no arrastra el motivo de un rechazo viejo).

Verificado línea por línea contra `VerificacionService.cs`: coincide exactamente con lo documentado en `README_PRACTICAS.md`.

#### 3.15-ter Admin / resolución de disputas (nuevo)

`POST /api/admin/trabajos/{id}/resolver-disputa`, rol Admin, body `{ favorA: "Cliente" | "Estudiante", motivo }`. Ver detalle en §3.8 y §4.6. Es la única vía por la que un trabajo en `Disputa` puede cerrarse sin que lo decida una de las partes.

#### 3.15-cuáter Materias — `api/materias` (nuevo)

Eje académico del Banco de Turnos: carrera + año mínimo para una materia con práctica clínica obligatoria. 6 endpoints:

| Método | Path | Rol | Descripción |
|---|---|---|---|
| GET | `/` | público (Admin puede sumar `incluirInactivas=true`) | Listado, filtrable por `carreraId` |
| GET | `/habilitadas` | Estudiante | Exactamente lo que pasaría la validación de publicación de una práctica — para que el selector del frontend no ofrezca algo que después se rechaza |
| POST | `/` | Admin | Alta |
| PUT | `/{id}` | Admin | Edición |
| POST | `/{id}/activar` | Admin | — |
| POST | `/{id}/desactivar` | Admin | Baja lógica: las prácticas ya publicadas la siguen referenciando |

UNIQUE `(carrera_id, nombre)`. Seed con materias reales de tres carreras (ver §6 y `README_PRACTICAS.md`), a diferencia del catálogo de servicios, marcado "de ejemplo": cada materia sale de un plan de estudios oficial citado con fuente (Odontología, Medicina Veterinaria, Kinesiología y Fisiatría — las tres de la UNNE).

#### 3.15-quinquies Facultad — `api/admin/facultad/usuarios` (nuevo, ODO-01)

Cuentas con rol `AdminFacultad`, para que la facultad gestione sus canales y colas sin tener los permisos del Admin de LEX. 3 endpoints, **solo rol Admin**:

| Método | Path | Descripción |
|---|---|---|
| POST | `/` | Alta. Body `{ email, nombreCompleto, telefono?, passwordInicial }`. 201 con `roles: ["AdminFacultad"]`; 400 si el email ya existe |
| GET | `/` | Cuentas de facultad, activas e inactivas, ordenadas por nombre |
| PUT | `/{id}/activo` | Body `{ activo }`. Baja o reactivación sin borrar. 204; 404 si el id no es una cuenta de facultad |

- **La cuenta no tiene perfil** de cliente ni de estudiante. Inicia sesión por el login común y recibe su rol en `usuario.roles`.
- **No existe una entidad "cátedra".** El nombre de la cuenta es solo texto. Puede haber una cuenta o varias, y todas tienen el mismo alcance: toda la facultad. Limitar una cuenta a ciertas materias o carreras queda para más adelante.
- **Limitación conocida:** la baja impide iniciar sesión, pero un token ya emitido sigue valiendo hasta que vence (`Jwt:ExpireMinutes`). La persona puede cambiar su contraseña inicial con `PUT /api/auth/password`, pero todavía no se la obliga.

Qué puede y qué no puede hacer el rol: §11.3-bis. Los endpoints de canales y colas están en `README_COLAS.md`.

#### 3.15-sexies Diagnosticos — `api/diagnosticos` + `api/inscripciones-diagnostico` + `api/derivaciones` (nuevo, ODO-02 y ODO-03)

El banco de pacientes de la facultad: clases de diagnóstico con cupo, atadas a una carrera (cualquiera de las existentes). Sin dinero y sin tablas compartidas con el Banco de Turnos ni con las colas. Las reglas viven en `Features/Diagnosticos/ReglasDiagnostico.cs` y las pruebas en `tests/Lex.Api.Tests/Diagnosticos/`.

| Quién | Endpoints |
|---|---|
| Público | `GET /api/diagnosticos` (con `incluirTodas=true` solo para facultad), `GET /api/diagnosticos/{id}`. Solo cantidades |
| Cliente | `POST /api/diagnosticos/{id}/inscripciones`, `GET /api/inscripciones-diagnostico/mias`, `POST /api/inscripciones-diagnostico/{id}/confirmar`, `DELETE /api/inscripciones-diagnostico/{id}` (baja lógica) |
| Admin y AdminFacultad | `POST`/`PUT /api/diagnosticos`, `POST /api/diagnosticos/{id}/cancelar`, `GET /api/diagnosticos/{id}/inscripciones`, `POST /api/inscripciones-diagnostico/{id}/asistencia` |

- **Cupo bajo concurrencia:** cada operación sobre una clase corre en una transacción con `pg_advisory_xact_lock` por clase (`BloqueoClaseDiagnostico`); un índice único parcial garantiza una sola inscripción activa por paciente.
- **Sin cron:** lo vencido (clase terminada → `Realizada`, falta de confirmación → `Cancelada`/`NoConfirmo`, subida desde la espera) se resuelve y se guarda al leer u operar (`ReglasDiagnostico.Resolver`, `ResolutorDiagnostico`).
- **Sin interruptores en ODO-02:** los endpoints están siempre encendidos y el bloqueo por ausencias (2 en 90 días → 14 días, por paciente) rige siempre. Los números viven en `DiagnosticoOptions`.

**Resultado y derivación (ODO-03).** Después de la clase, la facultad registra el resultado de una inscripción `Asistio` y, si es `Apto`, deriva al paciente a un tipo de clase (un `CanalPractica`). El paciente queda en la cola de ese canal, todavía sin fecha: la asignación y la confirmación son del sprint 2. La derivación **no** usa `EntradaCola` (que exige franjas y emparejamiento automático).

| Quién | Endpoints |
|---|---|
| Cliente | `GET /api/derivaciones/mias` (todas las del cliente, también las canceladas, de la más nueva a la más vieja). `GET /api/inscripciones-diagnostico/mias` suma `resultado` y `observacionPaciente` |
| Admin y AdminFacultad | `POST /api/inscripciones-diagnostico/{id}/resultado` (body `{ resultado, canalId?, observacionPaciente? }`), `GET /api/canales/{id}/derivaciones` (la cola: solo `EnCola`, por antigüedad, con DNI y teléfono de contacto) |

- **Validaciones:** el resultado va solo sobre `Asistio`. `Apto` exige un canal activo, para personas y de la misma carrera que la clase; `NoApto` no lleva canal y no deriva.
- **Correcciones** (mientras la derivación siga `EnCola`): cambiar de canal conserva la fecha y el lugar; pasar a `NoApto` deja la derivación `Cancelada` (no se borra); volver a `Apto` la devuelve a la cola, al final. Con el resultado cargado, la asistencia ya no se cambia.
- **Datos clínicos: no se guardan.** Solo el resultado y una observación corta para el paciente (hasta 300 caracteres).
- **`VenceEn`** = fecha de derivación + `VigenciaDerivacionDias` (45). Es informativo: en esta etapa no cancela nada.
- **Varias derivaciones:** un paciente puede estar en más de una cola (una por clase de diagnóstico). La regla de una práctica por día queda para la asignación de fechas.
- **Interruptor `Diagnostico:ExigirDiagnostico`** (apagado por defecto). Encendido, `POST /api/canales/{id}/cola/paciente` en un canal para personas exige una derivación `EnCola` a ese canal; si no, 400 "Primero tenés que pasar por una clase de diagnóstico.". Apagado, las colas siguen como antes.

### 3.16 Admin: el panel de ingresos y su techo

Sin cambios respecto a la auditoría original — el hallazgo sigue vigente tal cual se documentó en julio.

`GET /api/admin/ingresos` devuelve:

```csharp
IngresosAdminResponse(
    ComisionLiberada, ComisionRetenida, ComisionTotal,      // decimal
    CantidadTrabajosConPago, CantidadPagosLiberados,
    CantidadPagosRetenidos, CantidadPagosReembolsados,      // int
    IngresoPromedioPorTrabajoCompletado,                    // decimal
    BreakdownPorVertical: Dictionary<string, IngresosPorVertical>)

IngresosPorVertical(CantidadTrabajos, ComisionLiberada, ComisionRetenida)
```

**Lo que no expone, y por qué importa:**

| Falta | Consecuencia |
|---|---|
| **Volumen transaccionado (GMV)** | Agrega `Pago.MontoComisionCalculada`, nunca `MontoTotal`. `ComisionTotal` es el take rate, no lo que movió la plataforma |
| **Neto liberado al estudiante** | No suma los asientos `LiberacionEstudiante` |
| **Trabajos completados** | Solo hay `CantidadTrabajosConPago` (todos los pagos, cualquier estado) |
| **Pagos `ParcialmenteLiberado`** | ⚠ **No caen en ningún balde** (ver abajo) |

> ⚠ **Hallazgo significativo — verificado contra el código actual, sigue sin corregirse.** `PagoService.ObtenerIngresosLexAsync` (línea ~334-335) sigue filtrando `liberados` por `Estado == Liberado` y `retenidos` por `Estado == Retenido`. El estado `ParcialmenteLiberado`, activo desde Hito 2 Parte 3, **sigue sin entrar en ninguna de las dos ramas**. Un paquete de 4 clases con 2 sesiones marcadas tiene comisión **realmente cobrada** por LEX que no aparece en ningún número del panel — ni en liberada, ni en retenida, ni en el total. El trabajo sí se cuenta en `CantidadTrabajosConPago` y en su vertical, así que la fila muestra trabajos con $0 y $0. Con el Banco de Turnos sumando volumen de prácticas (aunque sin dinero) y el catálogo de Clase/Salud creciendo, el sesgo del panel hacia ProyectoCerrado se agrava en términos relativos. Documentado en `README_PAGOS.md`; requiere sumar sobre `MovimientoPago` en vez de sobre `Pago.Estado` para arreglarse. **Este reporte no encontró evidencia de que el Banco de Turnos agregue una nueva forma de subdeclarar comisión**, porque no mueve plata (§3.17-bis) — el hallazgo es exactamente el mismo que en julio, ni mejor ni peor.

### 3.17 Módulos pausados y placeholders

Sin cambios respecto a la auditoría original.

**Solicitudes** (5 endpoints: POST, GET, GET `/mias`, GET `{id}`, PATCH `{id}/cerrar`) y **Postulaciones** (4 endpoints) — ⏸ **PAUSADOS desde Sub-hito 1.1.**

Blindaje aplicado: `[ApiExplorerSettings(IgnoreApi = true)]` (invisibles en Swagger) + `[Authorize(Roles = "Admin")]` (inalcanzables para usuarios normales). El XML doc del controller lo declara explícitamente.

**Por qué:** el módulo modela demanda abierta (el cliente publica una necesidad, los estudiantes se postulan), que **entra en tensión con el catálogo cerrado**. Si un cliente puede pedir cualquier cosa por texto libre y un estudiante postularse, se elude la validación carrera + año mínimo que es el diferencial del producto. Las entidades (`Solicitud`, `Postulacion`) y sus tablas siguen vivas; se decidirá la forma final en el Sub-hito 1.4 (sigue pendiente, sin avances desde julio).

**Agencia** — 🔲 **PLACEHOLDER, sin cambios.**

Existen: el rol `Agencia` (sembrado), la entidad `PerfilAgencia`, su tabla, el registro como agencia en `AuthService`, la vista "Agencia" en el frontend y la página `/panel/agencia`. **No existen:** feature backend, controller, service ni un solo endpoint propio. `PerfilService` le prohíbe explícitamente activarse como estudiante.

### 3.17-bis Banco de Turnos: Practicas + Materias (módulo nuevo completo)

**Qué es y por qué es un agregado aparte.** El marketplace va en una dirección: el estudiante ofrece un servicio, el cliente lo contrata y paga, y la plata queda en escrow. El Banco de Turnos va en la **dirección contraria y sin dinero**: el estudiante de una carrera con práctica clínica obligatoria **publica la necesidad de un paciente** para una materia, y una persona **se inscribe sin costo**. Se encuentran en la cátedra, la práctica se hace bajo supervisión docente y el sistema registra la comparecencia con una **constancia** verificable.

Por eso es un agregado nuevo y no una cuarta vertical de `Servicio`/`Trabajo`:

- **No toca dinero en ningún punto**: sin `Pago`, `Trabajo`, `Sesion`, comisión ni movimientos contables. Los services del módulo no inyectan `PagoService`, `TrabajoService`, `TurnoService` ni `SesionService`, y no hay ninguna FK hacia esas tablas. Verificado: `PracticaController`/`PracticaService` no referencian ninguno de esos tipos.
- **No hereda los bugs abiertos del escrow.** Reusar la máquina de estados de `Trabajo` habría traído sus transiciones de disputa y reembolso.
- **El eje es académico, no comercial.** Lo que habilita a publicar es la materia de una carrera verificada, no una entrada del catálogo de servicios.

> **Confirmación explícita de alcance (instrucción de esta auditoría):** las colas de emparejamiento y canales del Banco de Turnos **no están en `main`** y no se documentan acá.

**Prerrequisito:** depende enteramente de que `EstadoVerificacion.Verificado` sea alcanzable (§3.2, §3.15-bis). Hasta esa migración, ningún estudiante real podía publicar ni servicios ni prácticas.

**Modelo (4 tablas nuevas):**

| Tabla | Para qué | Decisiones |
|---|---|---|
| `materia` | Eje académico: carrera + año mínimo | UNIQUE `(carrera_id, nombre)`. Baja lógica (`activa`) |
| `practica_clinica` | La necesidad publicada | `estado` string. `arancel` nullable **sin ninguna lógica** (punto de extensión para una decisión comercial futura: gratis vs. precio bajo; hoy siempre null, no se lee ni se valida) |
| `inscripcion_practica` | Un paciente inscripto, sin costo | **Índice único parcial** sobre `practica_clinica_id` `WHERE estado <> 'Cancelada'` — es lo único que garantiza el cupo de un paciente por práctica bajo inscripción concurrente, porque el chequeo del service (`Publicada`) no es atómico. La violación (SQLSTATE 23505) la atrapa `ErroresPostgres.EsViolacionUnica` y se traduce a 400 |
| `constancia_practica` | Evidencia de la comparecencia | Una por práctica (UNIQUE), código UNIQUE, snapshots por valor |

Todas las FKs son `Restrict` (loop global de `AppDbContext`): son registros de evidencia académica, no se borran en cascada.

**Estados:**

```
Publicada ──inscripción──► Cubierta ──asistencia──► Realizada
    │                         │
    │                         └──se cancela la inscripción──► Publicada
    ├──cancelar (futura)──► Cancelada ◄──cancelar (futura)── Cubierta
    └──pasa la fecha──► Vencida   (calculado, nunca persistido)
```

- **`Vencida` no se persiste.** Es una `Publicada` cuyo `FechaHoraInicio` ya llegó; se resuelve al leer, sin job programado (evitar infraestructura nueva y la ventana de inconsistencia entre que vence y que el job corre). El corte es el **inicio**, no el fin, porque desde el inicio ya no se puede inscribir nadie.
- **Inscripción:** `Inscripta → Asistio | NoAsistio`, o `Inscripta → Cancelada`. **No hay estado de confirmación** — decisión deliberada para no repetir la deuda de `ParcialmenteLiberado` (un valor de enum sin transición que lo alcance).
- Una `Cubierta` cuya fecha pasó sin asistencia registrada **sigue `Cubierta` para siempre**: no se puede cancelar hacia atrás; la única salida es que el estudiante marque asistencia.

**Reglas verificadas contra el código:**

- **Publicación:** reutiliza `ServicioPublicacionValidator.ValidarEstudianteAsync` (§3.4) + chequeo propio contra `Materia` (activa, de una carrera verificada, año mínimo alcanzado). `FechaHoraInicio` futura, duración 15-480 minutos, sin solape con otra práctica propia en `Publicada | Cubierta | Realizada` (comparación de intervalos en memoria, mismo patrón que `ValidadorTurnosService`).
- **Inscripción:** práctica `Publicada` y futura; paciente del cliente que inscribe (ajeno → 404); `Paciente.Tipo` debe coincidir con `TipoPacienteRequerido`; `requisitosAceptados` obligatorio en `true`, con timestamp guardado. **El estudiante no puede inscribirse en su propia práctica** (todo estudiante es también Cliente Particular).
- **Asistencia:** solo el estudiante dueño, solo sobre `Cubierta`, **solo desde `FechaHoraInicio`** (al revés que los turnos del marketplace, donde `Realizado` admite fecha futura — acá no se replica esa rareza porque la constancia es evidencia ante la cátedra). `asistio` es obligatorio en el body (no default a `false`). `NoAsistio` **también emite constancia**.
- **Cancelación:** la práctica solo la cancela el estudiante (arrastra la inscripción vigente); la inscripción la cancela cualquiera de las dos partes, y en ambos casos la práctica vuelve a `Publicada`. No hay cancelación hacia atrás ni plazo mínimo.
- **Visibilidad:** `GET /api/practicas/{id}` es público solo para `Publicada` y futura; cualquier otro estado → 404 (misma convención de privacidad que Pagos/Turnos/Sesiones).
- **Constancia:** código `LEX-XXXX-XXXX` (8 caracteres Crockford base32 sin `I L O U`, 40 bits, criptográficamente aleatorio, **nunca derivado del id**, para que el endpoint público de verificación no sea enumerable). `GET /api/constancias/{codigo}` (público) devuelve **solo** estudiante, materia, carrera, institución, fecha y asistencia — **ningún dato del paciente**. `GET /api/practicas/{id}/constancia` devuelve la constancia completa, pero solo a las partes.

**Endpoints (15 en total: 9 Practicas + 2 Inscripciones + 1 Constancias + 6 Materias — pero Materias 2 son de solo lectura pública y ya se listaron en §3.15-cuáter; Practicas e Inscripciones a continuación):**

| Endpoint | Acceso |
|---|---|
| `POST /api/practicas` | Estudiante |
| `GET /api/practicas/mias?estado=` | Estudiante |
| `POST /api/practicas/{id}/cancelar` `{ motivo? }` | Estudiante dueño |
| `POST /api/practicas/{id}/asistencia` `{ asistio, observaciones? }` | Estudiante dueño |
| `GET /api/practicas/{id}/constancia` | Partes |
| `GET /api/practicas/disponibles?carreraId=&tipoPaciente=&desde=&hasta=` | Público |
| `GET /api/practicas/{id}` | Público / partes |
| `POST /api/practicas/{id}/inscripcion` `{ pacienteId, requisitosAceptados }` | Usuario con perfil de cliente |
| `GET /api/practicas/por-recordar?horas=24` | Admin (ventana 1-168h) |
| `GET /api/inscripciones/mias` | Cliente |
| `POST /api/inscripciones/{id}/cancelar` `{ motivo? }` | Cliente o estudiante de la práctica |
| `GET /api/constancias/{codigo}` | Público |

**Recordatorios:** no hay infraestructura de notificaciones en el repo. `por-recordar` solo devuelve a quién habría que avisar (prácticas `Cubierta` que arrancan en la ventana, con emails de ambas partes) — es el gancho para un scheduler externo; el envío queda fuera de alcance.

**Zona horaria:** igual criterio que el resto de la agenda — UTC en la base, offset fijo AR (`Common/HorarioArgentina.cs`), filtros `desde`/`hasta` como fechas locales.

**Limitaciones conocidas (documentadas en `README_PRACTICAS.md`, verificadas como reales):**

- Sin validación cruzada contra la agenda del marketplace: una práctica y un `Turno` pago del mismo estudiante pueden solaparse.
- El chequeo de solape entre publicaciones del mismo estudiante no tiene lock; dos requests simultáneos podrían crear dos prácticas pisadas (riesgo bajo, un único usuario).
- Cupo de un paciente por práctica, fijo.
- El tipo de paciente no se valida contra la carrera (una práctica de Veterinaria con paciente humano es técnicamente publicable).
- `AnioCursado` es uno solo por estudiante, no por carrera (heredado de `PerfilEstudiante`): alguien con dos carreras en años distintos se evalúa con el mismo año para las dos.
- Sin PDF para la constancia; sin rate limit explícito en la verificación pública (mitigado por los 40 bits del código).

**Seed de materias:** a diferencia del catálogo de servicios, cada materia sale de un plan de estudios oficial citado con fuente (Odontología: Plan 134/2023 FOUNNE; Medicina Veterinaria: Res. 637/08-CS; Kinesiología y Fisiatría: Res. 501/03-CS y modif.). La carrera de Medicina Veterinaria se renombró desde "Veterinaria" con una migración dedicada (`RenombrarCarreraMedicinaVeterinaria`) que hace un `UPDATE` sobre la fila existente para no duplicarla ni perder los `EstudianteCarrera` ya verificados — ver §6.2.

---

## 4 — Backend: modelo de dominio

**38 entidades / 38 tablas** (antes 34; +4 del Banco de Turnos: `Materia`, `PracticaClinica`, `InscripcionPractica`, `ConstanciaPractica`). Agrupadas por área:

### 4.1 Identidad y usuarios

Sin cambios.

| Entidad | Campos que definen su semántica | Relaciones |
|---|---|---|
| `Usuario` | `email` (UNIQUE), `password_hash` (BCrypt), `nombre_completo`, `telefono`, `activo` | 1→N `UsuarioRol`; 1→1 con cada perfil |
| `Rol` | `nombre` (UNIQUE): Estudiante, Cliente, Agencia, Admin, AdminFacultad | N→M con Usuario |
| `UsuarioRol` | **PK compuesta `(RolId, UsuarioId)`** | tabla puente |
| `PerfilCliente` | **PK = FK a usuario**, `tipo_cliente` (enum int) | 1→1 con `DatosParticular` o `DatosEmpresa` |
| `PerfilEstudiante` | **PK = FK**, `bio`, `anio_cursado`, `calificacion_promedio` `(3,2)`, `cantidad_trabajos` | 1→N carreras, servicios, trabajos, **prácticas (nuevo)** |
| `PerfilAgencia` | **PK = FK** | placeholder |
| `DatosParticular` / `DatosEmpresa` | subtipos de cliente | 1→1 con `PerfilCliente` |

**Patrón "PK = FK":** sin cambios. Garantiza a nivel de schema que un usuario tenga a lo sumo un perfil de cada clase, sin necesidad de un UNIQUE adicional.

**Multi-rol es de primera clase:** sin cambios. Un mismo usuario puede ser Cliente y Estudiante simultáneamente.

### 4.2 Institucional

Sin cambios en la forma; sí cambió el contenido sembrado (§3.3, §6.2).

| Entidad | Semántica |
|---|---|
| `TipoInstitucion` | Universidad, terciario, etc. |
| `Institucion` | FK a tipo. Ej: UNNE |
| `Carrera` | FK a institución. Ahora incluye **Licenciatura en Kinesiología y Fisiatría** (nueva, agregada para el Banco de Turnos) y **Medicina Veterinaria** (renombrada desde "Veterinaria") |
| `EstudianteCarrera` | **PK compuesta `(EstudianteId, CarreraId)`** + `estado_verificacion` (enum **int**, deuda) + `anio_ingreso` + **campos nuevos de verificación**: `fecha_verificacion`, `documento_comprobante`, `verificado_por_usuario_id`, `observaciones_verificacion`, `motivo_rechazo` |
| `ProfesionalSupervisor` | `nombre`, `matricula`, FK a institución. Referenciado por `ServicioSalud` |

`EstudianteCarrera` sigue siendo **el corazón del diferencial de LEX**, y ahora también la puerta de entrada al Banco de Turnos (una `Materia` exige la misma carrera verificada).

> ✅ **Los cinco campos nuevos de `EstudianteCarrera`** (`FechaVerificacion`, `DocumentoComprobante`, `VerificadoPorUsuarioId`, `ObservacionesVerificacion`, `MotivoRechazo`) son los que hacen posible la bandeja de Admin del §3.15-bis. Vienen de la migración `VerificacionEstudiantes`.

### 4.3 Catálogo cerrado

Sin cambios.

| Entidad | Semántica |
|---|---|
| `CatalogoServicio` | `nombre` (UNIQUE), `descripcion`, `tipo_servicio` (**string**), `activo` |
| `CatalogoServicioCarrera` | **PK compuesta `(CatalogoServicioId, CarreraId)`** + **`anio_minimo`** |

El `anio_minimo` vive **en la relación, no en el servicio**, igual criterio que `Materia.AnioMinimo` en el Banco de Turnos (§4.3-bis): es lo que permite ampliar por convenio sin reescribir entradas existentes.

### 4.3-bis Banco de Turnos: modelo académico (nuevo)

| Entidad | Semántica | Relaciones |
|---|---|---|
| `Materia` | `nombre`, `carrera_id`, `anio_minimo`, `activa` (baja lógica). UNIQUE `(carrera_id, nombre)` | FK a `Carrera`; 1→N `PracticaClinica` |
| `PracticaClinica` | `estudiante_id`, `materia_id`, `fecha_hora_inicio`, `duracion_minutos` (15-480), `lugar` (texto libre), `tipo_paciente_requerido`, `requisitos_previos`, `estado` (string), `arancel` (nullable, sin lógica), `fecha_creacion`, `fecha_cancelacion`, `motivo_cancelacion` | FK a `PerfilEstudiante`, `Materia`; 1→N `InscripcionPractica`; 1→1 `ConstanciaPractica` |
| `InscripcionPractica` | `practica_clinica_id`, `cliente_id`, `paciente_id`, `estado` (string), `requisitos_aceptados`, `fecha_aceptacion_requisitos`, `fecha_inscripcion`, `fecha_cancelacion`, `motivo_cancelacion`. **Índice único parcial** sobre `practica_clinica_id WHERE estado <> 'Cancelada'` | FK a `PracticaClinica`, `PerfilCliente`, `Paciente` |
| `ConstanciaPractica` | `practica_clinica_id` (UNIQUE), `codigo` (UNIQUE), `fecha_emision`, `asistencia_registrada`, `observaciones` + **snapshots**: `nombre_estudiante`, `nombre_materia`, `nombre_carrera`, `nombre_institucion`, `nombre_paciente`, `tipo_paciente`, `fecha_practica` | FK a `PracticaClinica` |

**`arancel` es el único campo de todo el dominio que existe sin ninguna lógica asociada**: ni se lee, ni se valida, ni viaja en ningún DTO. Es un punto de extensión explícito para una decisión comercial todavía no tomada (¿la prestación es gratuita o de precio bajo?). Cuando se decida, necesitará su propia migración y tests — no basta con empezar a usarlo.

**Por qué `ConstanciaPractica` repite el patrón de snapshots de `Trabajo` (§4.5):** es evidencia ante la cátedra, y tiene que sobrevivir a que mañana cambie el nombre de la materia, la carrera, la institución o el perfil del estudiante. Sin la institución, "Odontología" a secas sería ambigua si LEX suma otra facultad con la misma carrera.

**Por qué el cupo de una sola inscripción vigente vive en un índice parcial y no en un `CHECK` ni en el service:** el service chequea que la práctica esté `Publicada` antes de inscribir, pero ese chequeo no es atómico — dos inscripciones concurrentes leerían ambas `Publicada`. El índice único parcial es la única garantía real sin bloqueos explícitos; la violación se atrapa con `ErroresPostgres.EsViolacionUnica` y se traduce a 400.

### 4.4 Servicios — jerarquía TPT

Sin cambios.

```
              servicio  (abstracta)
     id, estudiante_id, titulo, descripcion,
     imagen_url, precio (12,2), activo, fecha_publicacion
                     │
   ┌─────────────────┼─────────────────┐
   ▼                 ▼                 ▼
servicio_          servicio_        servicio_
proyecto_cerrado    clase            salud
─────────────      ─────────        ─────────
catalogo_servicio_id  materia       catalogo_servicio_id
plazo_entrega_dias    nivel         supervisor_id
revisiones_incluidas  modalidad     modalidad
formato_entrega       duracion_…    duracion_minutos_sesion
                      es_paquete
                      cantidad_sesiones_paquete
```

La PK de cada tabla hija **es también FK** a `servicio.id` (lo genera EF). El tipo de un servicio no es una columna: **es la subclase concreta que materializa EF**.

### 4.5 Trabajos — jerarquía TPT + snapshots

Sin cambios estructurales.

```
               trabajo  (abstracta)
   id, servicio_id, cliente_id, estudiante_id,
   titulo_snapshot, descripcion_snapshot, precio_acordado (12,2),
   estado (string), fecha_creacion, fecha_inicio, fecha_fin, xmin (nuevo, token de concurrencia)
                      │
   ┌──────────────────┼──────────────────┐
   ▼                  ▼                  ▼
trabajo_            trabajo_          trabajo_
proyecto_cerrado     clase             salud
────────────────    ─────────         ─────────
plazo_entrega_fecha materia_snapshot   catalogo_servicio_id_snapshot
revisiones_maximas  nivel_snapshot     catalogo_servicio_nombre_snapshot
revisiones_usadas   modalidad_snapshot catalogo_servicio_anio_minimo_snapshot
formato_entrega_…   duracion_…_snapshot supervisor_id_snapshot
                    es_paquete_snapshot supervisor_nombre_snapshot
                    cantidad_sesiones_  supervisor_matricula_snapshot
                      totales           paciente_id (FK real)
                    sesiones_completadas modalidad_salud_snapshot
                                        duracion_minutos_sesion_snapshot
                                        consentimiento_id
```

**Snapshots por valor — el patrón más importante del modelo, sin cambios.** Al contratar, el trabajo copia título, descripción y precio del servicio, más los campos propios de la vertical. En Salud copia además **nombre y matrícula del supervisor** y **nombre y año mínimo de la entrada del catálogo**. El Banco de Turnos aplica el mismo patrón en `ConstanciaPractica` (§4.3-bis).

**Los contadores viven en `TrabajoClase`, no en la base.** Sin cambios: `CantidadSesionesTotales` y `SesionesCompletadas` son propios de Clase.

**Novedad: `Trabajo` ahora lleva `xmin` como token de concurrencia** (§2.6), que EF expone como una propiedad de sombra `uint` sobre la columna de sistema del mismo nombre. No es una columna nueva ni requiere backfill.

### 4.6 Estados de trabajo — state machine

La state machine **no cambió** en sus transiciones declaradas, pero ahora tiene una **segunda vía de entrada a `Completado`/`Cancelado` desde `Disputa`** que no pasa por `PartesAutorizadas`.

```
                 ┌──────────────┐
                 │  Pendiente   │  (nace acá al contratar)
                 └──┬────────┬──┘
        estudiante  │        │  ambos
                    ▼        ▼
              ┌──────────┐  ┌───────────┐
              │ Aceptado │  │ Cancelado │ ◄──── (final)
              └──┬────┬──┘  └───────────┘
     estudiante  │    │ ambos     ▲  ▲  ▲
                 ▼    └───────────┘  │  │
           ┌──────────┐              │  │
           │ EnCurso  │──── ambos ───┘  │
           └──┬────┬──┘                 │
   estudiante │    │ ambos              │
              ▼    ▼                    │
      ┌───────────┐ ┌─────────┐         │
      │ Entregado │ │ Disputa │─ ambos ─┘
      └──┬─────┬──┘ └────┬────┘
 cliente │     │ ambos   │ cliente / ADMIN (nuevo, bypass)
         │     └────────►│
         ▼               ▼
    ┌────────────────────────┐
    │      Completado        │ ◄──── (final)
    └────────────────────────┘
```

Cualquier par `(actual, destino)` no declarado en `PartesAutorizadas` se rechaza con **400**. Si está declarado pero el actor no es la parte correcta, **403**. **Excepción nueva:** `ResolverDisputaAsync` (llamado solo por un Admin desde `Disputa`) no pasa por esta tabla en absoluto — decide `Cancelado` (a favor del cliente) o `Completado` (a favor del estudiante) directamente, sin verificar `ParteDe`.

**Semántica por vertical:** sin cambios.

| Estado | ProyectoCerrado | Clase | Salud |
|---|---|---|---|
| `EnCurso` | trabajando activamente | ≥1 sesión realizada | consentimiento firmado, práctica en ejecución |
| `Entregado` | **obligatorio** — subió entregables | **sin uso** | **sin uso** |
| `Completado` | cliente aprueba, libera pago | automático en la última sesión | automático al marcar la práctica |

**Novedad: liberación de turnos pendientes en toda transición hacia `Cancelado` o `Completado`** (`LiberarTurnosPendientesAsync`, §3.8). No es una transición nueva, es un efecto colateral nuevo de las dos transiciones finales existentes.

### 4.7 Pagos

Sin cambios estructurales en las entidades; sí en el ciclo de vida de `EstadoPago` (ver §3.12).

| Entidad | Campos clave |
|---|---|
| `Pago` | 1→1 con `Trabajo` (FK único). `monto_total` `(12,2)`, `porcentaje_comision_lex` `(5,2)` **snapshot**, `monto_comision_calculada`, `monto_a_estudiante`, `estado` (string), `fecha_creacion`, `fecha_liberacion`, `xmin` (nuevo, token de concurrencia) |
| `MovimientoPago` | `pago_id` (**Cascade**), `tipo` (string), `monto` `(12,2)`, `descripcion`, `fecha_movimiento`, `trabajo_historial_id` (traza opcional) |

Ciclo de vida de `EstadoPago` — **actualizado: el reembolso ya no es exclusivo de `Retenido`/`EnDisputa`**:

```
Retenido ──► Liberado                      (PC: completado; libera el REMANENTE)
   │
   ├──────► ParcialmenteLiberado ──► Liberado   (Clase/Salud: por sesión)
   │               │
   │               └──────────────► Reembolsado  (nuevo: reembolsa el REMANENTE, no el total)
   │
   ├──────► Reembolsado                    (cancelación, remanente)
   │
   └──────► EnDisputa ──► Liberado | Reembolsado
```

> ✅ **Corrección a la premisa de la auditoría original:** el diagrama de julio no tenía la flecha `ParcialmenteLiberado → Reembolsado`. Ahora existe (§3.12).

`MovimientoPago` es la **única relación con `Cascade`** además de las de la agenda: el libro cuelga del pago y no tiene sentido sin él.

### 4.8 Agenda

Sin cambios.

| Entidad | Semántica | Índices |
|---|---|---|
| `DisponibilidadEstudiante` | Bloque semanal: `dia_semana` (string), `hora_inicio`/`hora_fin` (`time without time zone`, **hora local AR**), `activo` | `(estudiante_id, dia_semana)` |
| `Turno` | Instancia concreta: `fecha_hora_inicio` (**UTC**), `duracion_minutos` (**copiada**, no leída del servicio), `estado`, `link_videollamada`, notas | `(estudiante_id, fecha_hora_inicio)`, `(cliente_id, fecha_hora_inicio)` — **no únicos** |
| `Sesion` | Vive dentro de un trabajo. `numero_sesion`, `estado`, `fecha_realizada`, `observaciones` | **`turno_id` UNIQUE**, `trabajo_id` |

**Reglas de borrado** (todo es `Restrict` por defecto, con excepciones declaradas después del loop global):

| Relación | OnDelete | Motivo |
|---|---|---|
| `movimiento_pago` → `pago` | Cascade | El libro no existe sin su pago |
| `disponibilidad_estudiante` → `perfil_estudiante` | Cascade | Preferencia sin valor contractual |
| `sesion` → `trabajo` | Cascade | La sesión es parte del trabajo |
| `sesion` → `turno` | **Restrict** | No se borra un turno con sesión viva |
| `turno` → perfiles | **Restrict** | Evidencia de un compromiso entre partes |
| `practica_clinica`, `inscripcion_practica`, `constancia_practica` → sus perfiles/materia (nuevo) | **Restrict** | Registros de evidencia académica, por el mismo loop global |

### 4.9 Salud específico

Sin cambios.

| Entidad | Campos |
|---|---|
| `Paciente` | `cliente_responsable_id`, `tipo` (**string**: Humano/Animal), `nombre_completo`, `es_titular`, `fecha_nacimiento`, `dni` (humano), `especie`/`raza` (animal), contacto de emergencia, `notas_relevantes` |
| `Consentimiento` | `texto_completo`, `aceptado_por_usuario_id`, `fecha_aceptacion`, **`ip_aceptacion`**, `trabajo_salud_id` (UNIQUE) |

**`Paciente` ahora también lo referencia el Banco de Turnos** (`InscripcionPractica.PacienteId`), sin cambios en la entidad misma — es un nuevo consumidor de una tabla existente, que hereda su brecha conocida (§3.14: sin PUT/DELETE).

### 4.10 Reseñas e historial

Sin cambios.

| Entidad | Semántica |
|---|---|
| `Resena` | `trabajo_id`, `autor_usuario_id`, `receptor_usuario_id`, `puntaje` (1–5), `comentario`. **UNIQUE `(trabajo_id, autor_usuario_id)`** |
| `TrabajoHistorial` | `trabajo_id`, `estado_anterior`, `estado_nuevo`, `fecha`, `usuario_id` |

---

## 5 — Backend: flujos de negocio

### 5.1 Registro de cliente

Sin cambios.

```
POST /api/auth/register { email, password, nombreCompleto, tipoRegistro: "Particular"|"Empresa"|"Agencia", … }
   │
   ├─ ¿email ya existe? ────► 400 EmailYaRegistradoException
   ├─ hash BCrypt de la password
   ├─ INSERT usuario
   ├─ INSERT usuario_rol (Cliente o Agencia)
   ├─ INSERT perfil_cliente (o perfil_agencia)
   └─ INSERT datos_particular | datos_empresa
```

Un solo `SaveChanges`. No emite token: hay que loguear.

### 5.2 Registro y activación de estudiante

**No existe registro directo como estudiante.** El camino es:

```
1. Registrarse como Cliente Particular       (§5.1)
2. POST /api/perfil/activar-estudiante { carreraId, bio, anioCursado, documentoComprobante? }
      ├─ ¿ya tiene perfil de estudiante?  ► 400
      ├─ ¿es Agencia?                     ► 403
      ├─ ¿es cliente Empresa?             ► 403  (solo Particulares)
      ├─ ¿la carrera existe?              ► 400
      ├─ ¿documentoComprobante viene y no es http(s)? ► 400 (nuevo)
      ├─ INSERT perfil_estudiante (bio, anio_cursado)
      ├─ INSERT usuario_rol (Estudiante)
      └─ INSERT estudiante_carrera (estado_verificacion = Pendiente, documento_comprobante)
3. POST /api/admin/verificaciones/{estudianteId}/{carreraId}/aprobar   (rol Admin, nuevo)
4. Recién ahí puede publicar servicios o prácticas del Banco de Turnos.
```

> ✅ **Corrección a la premisa de la auditoría original.** El documento de julio marcaba el paso 3 como el hueco más importante del producto: *"No hay endpoint, workflow ni pantalla que pase `EstudianteCarrera.EstadoVerificacion` de `Pendiente` a `Verificado`."* Eso ya no es así — existe la bandeja completa (§3.15-bis), verificada línea por línea contra `VerificacionService.cs`. **Lo que sigue siendo cierto:** el paso 3 depende enteramente de que un humano con rol Admin revise la bandeja; no hay automatización ni integración con un sistema académico real, y el comprobante es un link que el estudiante pega a mano, no un documento validado. Es un avance de proceso manual, no de verificación automática.

**Detalle de UX cableado en el frontend, sin cambios:** el token viejo no incluye el rol nuevo. `AuthContext` guarda las credenciales **en memoria** (`useRef`, nunca en cookie) y re-loguea para obtener un token fresco.

### 5.3 Publicación de servicio

Sin cambios.

```
POST /api/servicios/{vertical}
   │
   ├─ ValidarEstudianteAsync:
   │     · rol Estudiante activo               ► 400 si no
   │     · perfil de estudiante existe         ► 400 si no
   │     · ≥1 carrera VERIFICADA               ► 400 si no
   │     └─► EstudianteHabilitado(anioCursado, carrerasVerificadas)
   │
   ├─ [PC y Salud] ValidarCatalogoAsync:
   │     · entrada existe y activa             ► 400
   │     · TipoServicio coincide               ► 400
   │     · habilitada para alguna carrera suya ► 400
   │     · anioCursado >= MIN(anio_minimo)     ► 400 con mensaje explícito
   │
   ├─ [Clase] sin validación de catálogo (texto libre)
   ├─ [Salud] supervisor_id obligatorio (FK a profesional_supervisor)
   │
   └─ INSERT servicio + INSERT servicio_{vertical}   (TPT, un SaveChanges)
```

### 5.3-bis Publicación de una práctica clínica (Banco de Turnos, nuevo)

```
POST /api/practicas { materiaId, fechaHoraInicio (UTC), duracionMinutos, lugar,
                      tipoPacienteRequerido, requisitosPrevios? }
   │
   ├─ ValidarEstudianteAsync (reutilizado de §5.3): rol Estudiante + ≥1 carrera VERIFICADA
   ├─ la materia existe, está activa, pertenece a una carrera verificada del estudiante
   │     y el año cursado alcanza su anio_minimo                      ► 400
   ├─ fechaHoraInicio futura                                           ► 400
   ├─ duracionMinutos entre 15 y 480                                   ► 400
   ├─ sin solape con otra práctica propia en Publicada|Cubierta|Realizada ► 400
   └─ INSERT practica_clinica (Estado = Publicada)
```

No crea `Pago`, `Trabajo`, `Turno` ni `Sesion`: es el único flujo de contratación/publicación del backend que no toca el escrow.

### 5.4 Contratación

Sin cambios respecto a la auditoría original.

**ProyectoCerrado** — el más simple, sin agenda:

```
POST /api/trabajos/proyecto-cerrado { servicioId, notasCliente? }
   ├─ INSERT trabajo + trabajo_proyecto_cerrado   (snapshots)
   ├─ CrearPagoParaTrabajo → INSERT pago(Retenido)
   └─ INSERT movimiento_pago(Retencion, montoTotal)
   Estado inicial: Pendiente
```

**Clase** — con reserva atómica de N turnos:

```
POST /api/trabajos/clase { servicioId, slotsElegidos: [UTC…], notasCliente? }
   │
   ├─ cantidad de slots == cantidad_sesiones_paquete (o exactamente 1 si es suelta)
   │     ► 400 si no coincide. No se aceptan paquetes a medio agendar.
   │
   ├─ por cada slot, IValidadorTurnosService:
   │     · está en el futuro
   │     · cae dentro de un bloque de disponibilidad ACTIVO
   │     · no excede el fin del bloque considerando la duración
   │     · no solapa con turnos existentes (Reservado/Confirmado/Realizado)
   │     · no solapa con los OTROS slots del mismo paquete  ◄── clave
   │
   └─ TRANSACCIÓN:
        1. INSERT trabajo + trabajo_clase (snapshots, CantidadSesionesTotales = N)
        2. INSERT pago(Retenido) + movimiento(Retencion)
        3. INSERT N turnos  (nacen CONFIRMADOS, sin pasar por Reservado)
        4. INSERT N sesiones (Pendientes, numero_sesion 1..N)
      Si algo falla → rollback total.
```

**Salud** — con paciente, un solo slot, y consentimiento aparte:

```
POST /api/trabajos/salud { servicioId, pacienteId, slotElegido: UTC, notasCliente? }
   ├─ el paciente debe pertenecer al cliente
   ├─ snapshots extra: catálogo (id, nombre, año mínimo) + supervisor (id, nombre, matrícula)
   └─ misma transacción: trabajo + pago + 1 turno + 1 sesión

POST /api/trabajos/salud/{id}/consentimiento     ◄── paso SEPARADO, rol Cliente
   ├─ INSERT consentimiento (texto completo, usuario, fecha, IP)
   └─ UPDATE trabajo_salud.consentimiento_id
```

### 5.5 Ciclo de pago

**Actualizado: la fila de "Cancelar" ya no reembolsa el total.**

| Momento | Efecto contable | Estado resultante |
|---|---|---|
| Contratar | `MovimientoPago(Retencion, montoTotal)` | `Retenido` |
| Completar (PC) | `LiberacionEstudiante` + `ComisionLex` por el **remanente** | `Liberado` |
| Marcar sesión N de M (N<M) | `LiberacionEstudiante` + `ComisionLex` por `monto/M` redondeado | `ParcialmenteLiberado` |
| Marcar última sesión | los dos asientos **por el remanente exacto** | `Liberado` |
| Cancelar | `Reembolso(remanente)` — ⚠ **cambió de `montoTotal` a remanente** — si estaba `Retenido`/`EnDisputa`/`ParcialmenteLiberado` | `Reembolsado` |
| Disputar | **ningún asiento** — la plata se congela | `EnDisputa` |
| Resolver disputa (Admin, nuevo) | a favor del cliente: `Reembolso(remanente)` → `Reembolsado`. A favor del estudiante: `Liberacion(remanente)` → `Liberado` | `Cancelado` o `Completado` |

> ✅ **Corrección a la premisa de la auditoría original:** julio documentaba *"`Reembolso(montoTotal)` si estaba `Retenido`/`EnDisputa`"* y explícitamente excluía `ParcialmenteLiberado` por el riesgo de devolver de más. Eso se resolvió reescribiendo `ReembolsarPagoAsync` para calcular el remanente igual que `LiberarPagoTotalAsync` (§3.12). Ya no hay riesgo de sobre-reembolso, y `ParcialmenteLiberado` es reembolsable.

**Reembolso y `ParcialmenteLiberado` — texto actualizado:** reembolsar ya **no** exige que no se haya liberado nada; exige que haya **algo** de remanente para devolver, y si no lo hay no genera asiento (`if (remanente > 0)`). Lo que **sigue** sin poder hacerse es revertir fracciones **ya liberadas antes** del evento — eso necesitaría un asiento de tipo `Ajuste`, pendiente de la interfaz de admin.

### 5.6 Cancelación de turno

Sin cambios.

```
POST /api/turnos/{id}/cancelar { motivo? }
   ├─ el turno debe estar Reservado o Confirmado    ► 400
   ├─ el turno debe ser FUTURO                      ► 400 (no se reescribe el pasado)
   │
   └─ TRANSACCIÓN:
        turno → Cancelado
        sesión (si estaba Pendiente) → Cancelada
             │
             ├─ ¿NO es TrabajoClase (= Salud)? ──► cancelar el TRABAJO entero + reembolso del remanente
             │
             └─ ¿es TrabajoClase?
                  CantidadSesionesTotales -= 1
                  ├─ llegó a 0 ──────────────────► cancelar el trabajo + reembolso del remanente
                  ├─ SesionesCompletadas >= Totales ──► liberar remanente + COMPLETAR
                  └─ si no, no pasa nada más: el paquete simplemente es más chico
```

El pago **no se ajusta acá**: se recalcula al liberar/reembolsar, dividiendo por el `CantidadSesionesTotales` vigente en ese momento.

### 5.6-bis Cancelación de un trabajo completo (efecto nuevo sobre la agenda)

```
POST /api/trabajos/{id}/cancelar { motivo? }  (o /completar, o resolver-disputa)
   └─ AplicarTransicionAsync:
        ├─ efecto sobre el pago (Reembolso/Liberación del remanente, según destino)
        ├─ LiberarTurnosPendientesAsync(idTrabajo)   ◄── nuevo
        │     para cada sesión Pendiente del trabajo:
        │       sesión → Cancelada
        │       su turno (Reservado/Confirmado) → Cancelado
        └─ INSERT trabajo_historial
```

Es el complemento, en la dirección contraria, de §5.6: cancelar un turno puntual puede cancelar el trabajo entero, y ahora cancelar (o completar) el trabajo directamente también libera los turnos/sesiones que hubieran quedado pendientes, sin que nadie tenga que pasar antes por `POST /api/turnos/{id}/cancelar` uno por uno.

### 5.7 Marcado de sesión

Sin cambios.

```
POST /api/sesiones/{id}/realizar | /no-asistio   { observaciones? }
   ├─ ¿es el estudiante del trabajo?     ► 403 (404 si es ajena por completo)
   ├─ ¿la sesión está Pendiente?         ► 400
   │
   └─ TRANSACCIÓN:
        ├─ ¿trabajo en Aceptado? ──► IniciarAsync (state machine)
        │      └─ Salud sin consentimiento ──► 400 y ROLLBACK: la sesión NO se marca
        ├─ ¿trabajo en EnCurso? si no ► 400
        ├─ sesión → Realizada|NoAsistio, fecha_realizada = UtcNow
        ├─ turno  → Realizado|Ausente
        ├─ SesionesCompletadas += 1
        ├─ LiberarFraccionPagoPorSesionAsync(totales, esUltima)
        └─ ¿última? ──► CompletarPorSesionesAsync (trabajo → Completado)
```

### 5.8 Firma de consentimiento (Salud)

Sin cambios.

```
POST /api/trabajos/salud/{id}/consentimiento     rol Cliente
   ├─ el trabajo debe ser suyo
   ├─ genera el texto desde ConsentimientoTemplate
   ├─ INSERT consentimiento { texto_completo, aceptado_por_usuario_id,
   │                          fecha_aceptacion = UtcNow, ip_aceptacion }
   └─ UPDATE trabajo_salud.consentimiento_id
```

### 5.9 Registro de asistencia a una práctica clínica (Banco de Turnos, nuevo)

```
POST /api/practicas/{id}/asistencia { asistio, observaciones? }   rol Estudiante dueño
   ├─ ¿la práctica está Cubierta?                      ► 400 si no
   ├─ ¿ya llegó FechaHoraInicio?                        ► 400 si no (no se emite constancia de algo que no pasó)
   │
   └─ SaveChanges único:
        practica_clinica → Realizada
        inscripcion_practica → Asistio | NoAsistio
        INSERT constancia_practica (snapshots: estudiante, materia, carrera, institución, paciente, tipo, fecha)
          con código LEX-XXXX-XXXX único
```

A diferencia de §5.7, **no hay liberación de pago**: el Banco de Turnos no mueve dinero. La semejanza es solo estructural (un acto del estudiante que cierra un ciclo y genera evidencia documentada).

### 5.10 Resolución de disputa por un Admin (nuevo)

```
POST /api/admin/trabajos/{id}/resolver-disputa { favorA: "Cliente" | "Estudiante", motivo }
   ├─ motivo obligatorio                                ► 400
   ├─ ¿el trabajo está en Disputa?                       ► 400 si no
   │
   ├─ favorA == Cliente:
   │     AplicarTransicionAsync(destino = Cancelado)
   │       → ReembolsarPagoAsync (remanente retenido)
   │       → LiberarTurnosPendientesAsync
   │
   └─ favorA == Estudiante:
         AplicarTransicionAsync(destino = Completado)
           → LiberarPagoTotalAsync (remanente)
           → LiberarTurnosPendientesAsync
```

No pasa por `PartesAutorizadas`: el Admin resuelve directamente, sin ser parte del trabajo. **No revierte fracciones ya liberadas antes de abrirse la disputa** (limitación conocida, compartida con §3.12 y documentada en `README_PAGOS.md`).

---

## 6 — Backend: base de datos

### 6.1 Tablas — 38 (antes 34)

**Identidad (7, 8 con ambos subtipos):** `usuario`, `rol`, `usuario_rol`, `perfil_cliente`, `perfil_estudiante`, `perfil_agencia`, `datos_particular`, `datos_empresa`

**Institucional (5):** `tipo_institucion`, `institucion`, `carrera`, `estudiante_carrera`, `profesional_supervisor`

**Catálogo (2):** `catalogo_servicio`, `catalogo_servicio_carrera`

**Servicios TPT (4):** `servicio`, `servicio_proyecto_cerrado`, `servicio_clase`, `servicio_salud`

**Trabajos TPT (5):** `trabajo`, `trabajo_proyecto_cerrado`, `trabajo_clase`, `trabajo_salud`, `trabajo_historial`

**Dinero (2):** `pago`, `movimiento_pago`

**Agenda (3):** `disponibilidad_estudiante`, `turno`, `sesion`

**Salud (2):** `paciente`, `consentimiento`

**Reputación (1):** `resena`

**Banco de Turnos (4, nuevo):** `materia`, `practica_clinica`, `inscripcion_practica`, `constancia_practica`

**Clases de diagnóstico (3, nuevo, ODO-02 y ODO-03):** `clase_diagnostico`, `inscripcion_diagnostico` (migración `20261220002401_AgregarClasesDiagnostico`), `derivacion_paciente` (migración `20261222230110_AgregarResultadoYDerivacionDiagnostico`, que además suma `resultado` y `observacion_paciente` a `inscripcion_diagnostico`)

**Pausado (2):** `solicitud`, `postulacion`

### 6.2 Migraciones — 9 (antes 5)

| # | Nombre | Contenido |
|---|---|---|
| 1 | `20260714065244_InitialCreate` | Schema completo post-refactor (PostgreSQL) |
| 2 | `20260715171413_TrabajoTpt` | Jerarquía TPT de Trabajo + snapshots |
| 3 | `20260715235746_PagosConMovimientos` | `movimiento_pago` + campos de `pago` |
| 4 | `20260716085504_AjusteDefaultFechaCreacion` | `DROP DEFAULT` de `pago.fecha_creacion` |
| 5 | `20260716230322_TurnosYSesiones` | Agenda completa |
| 6 | `20261021203936_VerificacionEstudiantes` | Campos nuevos de `estudiante_carrera` (comprobante, resolución, observaciones). En commit propio, revertible sin arrastrar el Banco de Turnos |
| 7 | `20261021204321_BancoDeTurnosPracticas` | `materia`, `practica_clinica`, `inscripcion_practica`, `constancia_practica` + índice único parcial |
| 8 | `20261021213551_RenombrarCarreraMedicinaVeterinaria` | `UPDATE` sobre la carrera existente, acotado a UNNE, antes del seed (ver abajo) |
| 9 | `20261101002656_ConcurrenciaOptimistaXmin` | Agrega `xmin` como propiedad de concurrencia en `Trabajo` y `Pago`. **Sin SQL**: la columna de sistema ya existe |

**La migración 4 sigue sin cambios de contenido**, documentada igual que en la auditoría original (DROP DEFAULT de un `-infinity` que había quedado pegado por un backfill de la migración 3).

**La migración 8 (`RenombrarCarreraMedicinaVeterinaria`) merece explicación, es nueva.** La carrera se llamaba "Veterinaria" en el seed y se renombró a su nombre oficial. No alcanzaba con cambiar el string del seed: el seed es idempotente **por nombre**, así que habría creado una segunda carrera con su propio catálogo y materias, dejando la vieja (con los `EstudianteCarrera` ya verificados) huérfana — esos estudiantes se habrían quedado sin poder publicar, sin ningún error visible. La migración hace un `UPDATE` acotado a la institución UNNE sobre la fila existente: `carrera_id` no cambia, y todo lo que la referencia sigue en su lugar. Tiene test dedicado (`RenombrarCarreraMedicinaVeterinariaTests`) que verifica el `Up`, el `Down` y que el seed posterior no duplica.

Se aplican **automáticamente al arrancar** (`Program.cs:137`, `await db.Database.MigrateAsync()`) seguido del seeder base. Sin cambios en el mecanismo.

### 6.3 Convenciones de columnas

Sin cambios, salvo la columna de sistema nueva.

- **snake_case** en toda la DB, declarado con `[Column("...")]`.
- **Fechas:** `timestamp with time zone` (timestamptz). Npgsql exige `Kind = Utc`.
- **Horas de disponibilidad:** `time without time zone` — son horas locales AR, no instantes.
- **Dinero:** `numeric(12,2)`. El porcentaje de comisión, `numeric(5,2)`. La calificación promedio, `(3,2)`.
- **Enums nuevos:** `text` vía `HasConversion<string>()`. Enums viejos: `integer`.
- **Concurrencia (nuevo):** `Trabajo` y `Pago` exponen `xmin` (`uint`, columna de sistema de Postgres) como `IsConcurrencyToken()`. No es una columna propia: no aparece en ningún `CREATE TABLE` ni `ADD COLUMN` de las migraciones, solo en el modelo de EF.

### 6.4 Índices

**Actualizado con los índices nuevos del Banco de Turnos.**

| Índice | Tipo | Para qué |
|---|---|---|
| `usuario.email` | UNIQUE | Login |
| `rol.nombre` | UNIQUE | Lookup de roles |
| `catalogo_servicio.nombre` | UNIQUE | Evitar entradas duplicadas |
| `resena (trabajo_id, autor_usuario_id)` | UNIQUE | Una reseña por autor y trabajo |
| `sesion.turno_id` | UNIQUE | 1→1 turno-sesión |
| `consentimiento.trabajo_salud_id` | UNIQUE | Un consentimiento por trabajo |
| `pago.trabajo_id` | UNIQUE (vía 1→1) | Un pago por trabajo |
| `turno (estudiante_id, fecha_hora_inicio)` | normal | Detección de choques al reservar |
| `turno (cliente_id, fecha_hora_inicio)` | normal | Agenda del cliente |
| `disponibilidad (estudiante_id, dia_semana)` | normal | Bloques de un estudiante |
| `sesion.trabajo_id` | normal | Listado de sesiones |
| `materia (carrera_id, nombre)` | UNIQUE (nuevo) | Evitar materias duplicadas por carrera |
| `inscripcion_practica.practica_clinica_id` | **UNIQUE PARCIAL** `WHERE estado <> 'Cancelada'` (nuevo) | Cupo de un paciente por práctica bajo concurrencia — la única garantía real sin locks explícitos |
| `constancia_practica.practica_clinica_id` | UNIQUE (nuevo) | Una constancia por práctica; frena la doble emisión por doble click |
| `constancia_practica.codigo` | UNIQUE (nuevo) | Código de verificación pública |
| `inscripcion_diagnostico.paciente_id` | **UNIQUE PARCIAL** `WHERE estado IN ('Inscripta','EnEspera','Confirmada')` (nuevo, ODO-02) | Una sola inscripción activa a diagnóstico por paciente, también bajo concurrencia |
| `derivacion_paciente.inscripcion_diagnostico_id` | UNIQUE (nuevo, ODO-03) | Una derivación por inscripción: corregir el resultado modifica la misma fila |

### 6.5 Supabase

Sin cambios.

- **Session pooler, puerto 5432**, para migrations **y** runtime.
- **Nunca el transaction pooler (6543).** Colgó las migrations con "Timeout during reading attempt": el DDL de EF Core no es compatible con el modo transaction del pooler.

```bash
dotnet ef migrations add <Nombre> --project Lex.Api.csproj
dotnet ef database update --project Lex.Api.csproj
dotnet ef migrations list --project Lex.Api.csproj
```

Como `Lex.sln` y `Lex.Api.csproj` conviven en la misma carpeta, **siempre hay que especificar el proyecto**.

### 6.6 `lex_schema.sql`

Sin cambios de contenido ni de advertencia: sigue siendo un esquema de referencia de diseño en dialecto portable estilo MySQL, que EF no consume, y que **no se verificó si incluye las tablas del Banco de Turnos** — dado que ya estaba marcado como potencialmente desalineado en julio, y esta auditoría no encontró motivo para revisar su alineación ahora.

### 6.7 Tests de integración (nuevo desde la auditoría original)

**`tests/Lex.Api.Tests`**, fuera de `backend/` (porque `Lex.Api.csproj`, SDK Web, compila todo `.cs` debajo de su propia carpeta — un proyecto de tests adentro terminaría compilado dentro de la API). xUnit + Testcontainers + `WebApplicationFactory<Program>` contra un `postgres:16` efímero: la API arranca como en producción, con migraciones y seed reales, y los escenarios se arman contra los mismos endpoints que usa el frontend.

Archivos verificados en el repo (15 archivos de test, agrupados por área):

| Carpeta | Contenido |
|---|---|
| `Infra/` | `ApiCliente` (cliente HTTP de test), `LexApiFactory` (arranque contra Testcontainers) |
| `Admin/` | `ResolverDisputaTests` |
| `Datos/` | `RenombrarCarreraMedicinaVeterinariaTests` |
| `Pagos/` | `ConcurrenciaTests` (choques de `xmin` → 409), `ReembolsoParcialTests` (reembolso del remanente sobre `ParcialmenteLiberado`) |
| `Practicas/` | `CaminoVerificacionE2ETests`, `ConstanciaTests`, `HabilitacionTests`, `InscripcionTests` |
| `Servicios/` | `TarjetaServicioTests` |
| `Trabajos/` | `CancelarClaseConPagoParcialTests`, `CancelarTrabajoLiberaTurnosTests`, `ListarTrabajosFiltradoTests` |
| `Turnos/` | `CancelacionTurnoTests` |

Los nombres de archivo confirman, independientemente de las afirmaciones de este documento, que cada novedad mencionada en §2-§5 tiene cobertura: filtrado de `GET /api/trabajos` por usuario, liberación de turnos al cancelar un trabajo, reembolso parcial, concurrencia con `xmin`, resolución de disputas por Admin, el camino completo de verificación, y el renombre de carrera.

**CI:** `.github/workflows/backend-tests.yml` corre `dotnet test tests/Lex.Api.Tests/Lex.Api.Tests.csproj` en `ubuntu-latest` (que trae Docker, lo único que pide Testcontainers) en cada push a `main` y en cada PR que toque `backend/`, `tests/` o el propio workflow. Publica los resultados en formato `.trx` como artifact, `always()` (incluso si el job falla). Timeout de 20 minutos.

**En una máquina sin Docker, `dotnet test tests/Lex.Api.Tests` falla al levantar el contenedor, no por el código** — esto es una limitación de entorno, no un bug.

```bash
dotnet test tests/Lex.Api.Tests   # necesita Docker
```

---

## 7 — Frontend: arquitectura general

### 7.1 Estructura

```
frontend/
├── app/            App Router — 23 páginas + 4 especiales raíz + panel/layout.tsx + 1 loading de ruta + 6 componentes locales + globals.css
├── components/     77 archivos (70 .tsx + 7 .ts) escritos a mano, en raíz + 5 subcarpetas (ds/, panel/, practicas/, publico/, trabajo/)
├── contexts/       2 contextos: AuthContext y MenuContext
├── lib/            24 archivos: api + session + apariencia + navegación + fechas + pendientes + 3 hooks + 15 dominios
├── e2e/            Suite Playwright (mock-server.mjs, fixtures, smoke, visual claro/oscuro, 76 capturas base)
├── public/         5 SVG del template Next
├── AGENTS.md       advertencia sobre breaking changes de Next 16
└── CLAUDE.md       incluye @AGENTS.md
```

Profundidad máxima real de ruta: 3 niveles debajo de `app/` (`app/panel/admin/verificaciones`, `app/panel/trabajos/[id]`, `app/servicios/[id]/contratar-clase`, `app/servicios/[id]/contratar-salud`). Sin carpeta `src/`, sin route groups y con **un** layout anidado (`app/panel/layout.tsx`).

`frontend/CLAUDE.md` incluye `AGENTS.md`, cuyo texto completo es una advertencia: *"This is NOT the Next.js you know"* — la versión 16 introduce breaking changes respecto a 13/14/15 (por ejemplo, `params` y `searchParams` como `Promise`) y exige revisar `node_modules/next/dist/docs/` antes de asumir comportamiento.

> **⚠ inconsistencia menor:** `frontend/README.md` conserva el texto boilerplate de `create-next-app` y afirma que el proyecto carga la fuente `Geist`, cuando en `app/layout.tsx` se reemplazó primero por `Onest` y, desde `feat/marca-original`, por `Poppins`.

### 7.2 Server vs Client Components

El criterio original («público = Server, autenticado = Client») se amplió tras el rediseño: ahora **11 páginas** (`page.tsx`) y **2 archivos especiales/layout** (`app/layout.tsx`, `app/panel/layout.tsx`), junto con `loading.tsx`, `not-found.tsx`, `servicios/[id]/loading.tsx` y 2 componentes locales (`ServicioDetalle.tsx`, `FormularioCodigo.tsx`), son Server Components.

| Archivo en `app/` | Tipo | Por qué es Server Component |
|---|---|---|
| `app/page.tsx` | Página | Catálogo público con `<Suspense>` y filtros por URL — SEO y primer byte en servidor |
| `app/servicios/[id]/page.tsx` | Página | Ficha pública + `generateMetadata` con OpenGraph + preconsulta de agenda |
| `app/servicios/[id]/ServicioDetalle.tsx` | Local | Presentacional puro del detalle del servicio |
| `app/estudiantes/[id]/page.tsx` | Página | Portafolio público + `generateMetadata` + reseñas y credenciales verificadas |
| `app/practicas/page.tsx` | Página | Banco de Turnos público con filtros GET planos y `<Suspense>` |
| `app/practicas/[id]/page.tsx` | Página | Detalle de turno público (con token opcional si hay sesión, para ver turnos cubiertos/propios) |
| `app/constancias/page.tsx` | Página | Buscador por código con redirección server-side desde `?codigo=` (funciona sin JS) |
| `app/constancias/FormularioCodigo.tsx` | Local | `<form method="get">` plano sin estado en cliente |
| `app/constancias/[codigo]/page.tsx` | Página | Verificación pública de constancia emitida por LEX |
| `app/login/page.tsx`, `app/registro/page.tsx` | Páginas | Exportan `metadata`, validan `?volver=` con `rutaSegura()` y delegan a formularios Client |
| `app/panel/layout.tsx` | Layout | Compone la grilla del panel (`Lateral` + `children` + `BarraTemporal`) dentro de `RequireRole` |
| `app/panel/page.tsx`, `app/panel/perfil/page.tsx` | Páginas | Wrappers delgados con `metadata` que montan `<Inicio />` y `<Perfil />` (Client) |
| `app/layout.tsx`, `loading.tsx`, `not-found.tsx`, `servicios/[id]/loading.tsx` | Especiales | Root HTML + script de apariencia, skeletons y 404 |

**Frontera servidor/cliente:** todas las páginas públicas indexables renderizan su contenido principal y metadatos en el servidor y aíslan únicamente los flujos interactivos en Client Components (`PanelContratacion`, `InscripcionPanel`, `FormularioLogin`, `FormularioRegistro`). Las 12 páginas restantes (`contratar-clase`, `contratar-salud` y el resto de `/panel/*`) son Client Components porque consumen `AuthContext`, hooks de estado o formularios complejos; además `panel/layout.tsx` envuelve todo el subárbol `/panel` en `<RequireRole>` (client boundary).

`lib/api.ts` resuelve el token **desde ambos mundos** con un import dinámico explícitamente comentado:

```ts
if (typeof document !== "undefined") {
  // Client Component: leer document.cookie
}
const { cookies } = await import("next/headers");  // import DINÁMICO a propósito
```

El import es dinámico porque `next/headers` es server-only y un import estático arriba rompería el bundle de cliente (`api.ts` lo consumen ambos). Gracias a esto, `obtenerPractica()` en `/practicas/[id]` puede enviar el `Bearer` si existe cookie en el request SSR.

**La protección de rutas sigue siendo 100% client-side:** no hay `middleware.ts` ni validación de sesión en el servidor para `/panel/*` ni `/servicios/[id]/contratar-*`. El HTML inicial de esas rutas entrega el spinner de `RequireRole` y los datos protegidos recién llegan desde el navegador contra la API con el JWT.

### 7.3 Autenticación

- **JWT en cookie `lex_token`**, no en `localStorage`. Decisión documentada en `lib/session.ts` por dos motivos: sobrevive al refresh siendo legible en SSR si se agrega middleware o Server Components autenticados, y `localStorage` no existe en el servidor.
- **La cookie NO es `httpOnly`**, a propósito: el cliente necesita leerla para armar `Authorization: Bearer`. Lleva `SameSite=Lax`; `Secure` solo si `location.protocol === "https:"`. El comentario reconoce que en producción lo ideal sería una cookie `httpOnly` emitida por el backend.
- **Cuatro cookies:** `lex_token`, `lex_user`, `lex_identidad` y `lex_vista`. Todas expiran junto al token (`expiresUtc`).
- **El JWT nunca se decodifica en el cliente.** Es opaco para el frontend; los roles reales, `esEstudiante`, `puedeActivarEstudiante` y `carreras` salen de `GET /api/perfil/yo`.
- **Refresco en memoria al activar estudiante (`credsRef`):** al loguear, `AuthContext` guarda email y contraseña en un `useRef` en memoria (nunca en cookies). Si la persona activa el rol `Estudiante`, `refrescarSesion()` re-loguea silenciosamente para obtener un JWT actualizado con el rol nuevo; si recargó la página antes y `credsRef` está vacío, lanza `"NO_CREDS"` y la UI pide re-login manual.
- **`RequireRole`** (`components/RequireRole.tsx`): mientras `loading` o `!isAuthenticated` → spinner a pantalla completa (`min-h-dvh`); sin sesión → `router.replace("/login?volver=...")` preservando `pathname + search`; con sesión pero rol no permitido → pantalla `<Vacio>` («Esta sección no es para tu cuenta»); rol válido → `children`.
- **Prevención de open redirect:** `login/page.tsx` y `registro/page.tsx` pasan el parámetro `?volver=` por `rutaSegura()` (`components/publico/Acceso.tsx`), que solo acepta rutas internas que empiezan con `/` y descarta `//`.

### 7.4 Navegación agrupada (D2) y vestigios del sistema de vistas

El rediseño (**decisión D2**, documentada en `Navbar.tsx`, `lib/navegacion.ts`, `PanelContratacion.tsx` y `app/panel/trabajos/page.tsx`) **eliminó el selector de vistas (`ViewSwitcher`) de la interfaz**. Un usuario con múltiples roles ya no alterna entre modos excluyentes: la navegación autenticada centralizada en `lib/navegacion.ts` (`seccionesDe(roles, identidad)`) muestra **simultáneamente** todas las secciones que corresponden a la cuenta, compartidas entre el cajón del `Navbar` y el `Lateral` del panel:

| Sección en `seccionesDe` | Condición | Ítems (rutas) |
|---|---|---|
| *(sin título)* | Siempre con sesión | `Inicio` (`/panel`) |
| `Como estudiante` | `identidad?.esEstudiante \|\| roles.includes("Estudiante")` | `Mis servicios` (`/panel/servicios`), `Agenda y disponibilidad` (`/panel/disponibilidad`), `Trabajos recibidos` (`/panel/trabajos?como=estudiante`), `Turnos que publico` (`/panel/practicas`), `Perfil y verificación` (`/panel/perfil`) |
| `Como cliente` | `roles.includes("Cliente")` | `Contrataciones` (`/panel/trabajos?como=cliente`), `Mis turnos del Banco` (`/panel/inscripciones`), `Personas y mascotas` (`/panel/pacientes`) |
| `Agencia` | `roles.includes("Agencia")` | `Panel de agencia` (`/panel/agencia`) |
| `Administración` | `roles.includes("Admin")` | `Ingresos` (`/panel/admin`), `Verificaciones` (`/panel/admin/verificaciones`) |
| `Explorar` | Siempre con sesión | `Catálogo de servicios` (`/`), `Banco de Turnos` (`/practicas`) |

Además:
- **`Admin` ya es alcanzable desde la UI:** figura como sección propia en `Cajon` y `Lateral`, y también aparece en el bloque «Lo tuyo» de `Inicio` (`/panel`).
- En `PanelContratacion` puede contratar cualquiera con rol `Cliente` aunque también sea `Estudiante` (salvo en su propio servicio), sin tener que cambiar de vista primero.

> **⚠ inconsistencia — vestigios del sistema de vistas:** aunque `ViewSwitcher` y `NAV_POR_VISTA` desaparecieron de la UI, toda la maquinaria de `Vista` (`"Cliente" | "Estudiante" | "Agencia"`) sigue viva por debajo: `lib/perfil.ts` (`vistasDisponiblesDe`, `vistaPorDefecto`), `lib/session.ts` (cookie `lex_vista`), `AuthContext` (`vistaActiva`, `cambiarVista`), `RequireRole` (prop opcional `vista` que fuerza `cambiarVista` al entrar), `ActivarEstudianteModal` (llama `cambiarVista("Estudiante")`) y el chip `"Vista Agencia"` en `app/panel/agencia/page.tsx`. Ningún menú ni pantalla actual lee `vistaActiva` para filtrar o decidir UI.

> **⚠ inconsistencia — `BarraTemporal` vs `MenuContext`:** `contexts/MenuContext.tsx` documenta que el estado del cajón lo comparten el botón «Menú» del `Navbar` y la pestaña «Menú» de `BarraInferior`. Sin embargo, `app/layout.tsx` no monta `BarraInferior`; en su lugar, `app/panel/layout.tsx` monta `components/panel/BarraTemporal.tsx` (comentada como temporal para probar antes de integrarla al layout raíz), la cual pasa `menuAbierto={false}` y simula la apertura haciendo `document.querySelector('header button[aria-haspopup="dialog"]')?.click()`. Consecuencia: `BarraInferior` **solo aparece dentro de `/panel/*`** (en mobile `< 1024 px`), aunque `BarraInferior.tsx` contempla estado activo para `/` y `/practicas`.

### 7.5 Dependencias, fetching y estado compartido

- **Dependencias de producción:** siguen siendo exactamente cuatro — `next` (`16.2.9`), `react` (`19.2.4`), `react-dom` (`19.2.4`) y `date-fns` (`^4.4.0`). No hay react-query, SWR, axios, zustand, redux, radix, shadcn, lucide, react-hook-form, zod ni framer-motion.
- **Dependencias de desarrollo:** `@tailwindcss/postcss`, `tailwindcss` (`^4`), `typescript` (`^5`), `eslint` (`^9`), `eslint-config-next` (`16.2.9`), `@playwright/test` (`^1.64.1`) y `axe-core` (`^4.14.0`).
- **Patrón de fetching:** conviven tres mecanismos en los Client Components:
  1. `useEffect` + `useState` con bandera de cancelación (`verificaciones`, `trabajos`, `admin`, `ResenasTrabajo`, `InscripcionPanel`, contrataciones).
  2. **`useCarga(clave, cargador)`** (`components/panel/useCarga.ts`): hook genérico introducido en el panel que encapsula `cargando / datos / error / reintentar` y reejecuta el efecto cuando cambia la clave lógica (ej. al cambiar carrera o año en los formularios del catálogo).
  3. **Store compartido `lib/pendientes.ts`:** implementado a mano sobre `useSyncExternalStore` para `GET /api/trabajos/mios`. Deduplica llamadas simultáneas y cachea por **30 segundos** (salvo `forzar = true`) los contadores de «trabajos donde te toca actuar» consumidos a la vez por `Navbar`, `BarraInferior`, `Lateral` e `Inicio`.

### 7.6 Zona horaria — enfoque tz-seguro

La API entrega instantes UTC y las horas visibles deben mostrarse siempre en hora argentina (**UTC-3 fijo**, replicando `Common/HorarioArgentina.cs` del backend) sin depender del reloj del dispositivo ni sufrir doble corrimiento si el navegador ya está en UTC-3. El frontend resuelve esto de tres maneras según el módulo:

1. **`lib/fechas.ts` (`relojAR`, `formatFechaHoraCortaAR`):** resta 3 horas (`OFFSET_AR_MS`) al instante UTC y arma un `Date` local leyendo sus getters UTC (`getUTCFullYear()`, `getUTCMonth()`, etc.) para pasárselo a `date-fns` (`format(..., "dd/MM/yyyy HH:mm")`). Usado en `HistorialTrabajo`, `PagoProgreso` y `SesionesLista`. `SelectorSlots.tsx` replica el mismo truco con sus funciones locales `arDisplayDate` y `hoyAr`.
2. **`lib/practicas.ts`:** aplica la resta de 3 horas y formatea con `Intl.DateTimeFormat("es-AR", { timeZone: "UTC" })` (`formatFechaAR`, `formatHoraAR`, `formatFechaHoraAR`).
3. **Zona explícita IANA (`timeZone: "America/Argentina/Buenos_Aires"`):** usada directamente en `Intl.DateTimeFormat` dentro de `app/panel/practicas/page.tsx` (`dia()`) y `components/panel/Inicio.tsx` (`fechaLarga`).

> **⚠ inconsistencia:** `formatFecha()` en `lib/servicios.ts` (usada en `DetalleProyectoCerrado`, `DetalleSalud`, `ResenasList` y `ResenasTrabajo`) sigue llamando a `new Date(iso).toLocaleDateString("es-AR", { day: "numeric", month: "long", year: "numeric" })` **sin especificar `timeZone`**, por lo que alrededor de la medianoche depende del huso del navegador o del servidor donde corra SSR. (`PacienteCard.tsx` sí pasa `timeZone: "UTC"` para fechas de nacimiento).

### 7.7 Sistema de diseño y apariencia

El rediseño completo reemplazó el tema inicial índigo/Geist por un sistema propio definido en `app/globals.css`. Una segunda pasada ("marca original", rama `feat/marca-original`) priorizó el manual de identidad de LEX sobre la base Iris + violeta Jacarandá de ese rediseño: cambian los colores de marca y la tipografía; estructura, componentes y reglas de accesibilidad siguen siendo los mismos.

- **Tokens Tailwind 4 (`@theme`):** resetea la paleta por defecto (`--color-*: initial;`) y define tokens semánticos propios: fondos (`--color-canvas: #F4F6F9`, `--color-surface`, `--color-surface-2`, `--color-surface-3`), texto (`--color-ink: #313C47`, `--color-ink-2`, `--color-ink-3`), marca azul profundo (`--color-brand: #383dbb`, `--color-brand-soft: #4746D2` solo para manchas decorativas, `--color-on-brand`), acento lima (`--color-accent: #C0DE3F` con `--color-on-accent` oscuro encima, nunca blanco), link/foco en azul profundo (`--color-link`, `--color-focus`), credencial en azul profundo con texto blanco (`--color-cred`, `--color-on-cred`), estados (`ok` reutiliza el lima, `warn`, `danger`, `info` corrido de matiz para no confundirse con el azul de marca, `star`), colores por vertical (`v-proyecto`, `v-clases`, `v-salud`, sin cambios), radios (`control` 12 px, `button` 14 px, `notice` 16 px, `card` 20 px, `sheet` 28 px), sombras y curvas de animación (`--ease-panel`, `--ease-panel-salida`). Los derivados que el manual no fija (`ink-3`, `line-strong`, `surface-3`, `accent-hover`, `selection`) se calcularon para pasar WCAG AA; el script `e2e/scripts/contraste-marca-original.mjs` lee los tokens reales de `globals.css` y verifica esos pares.
- **Tipografía:** `Poppins` vía `next/font/google` (`--font-poppins`, pesos 300/400/500/700 según el manual: Light/Regular/Medium/Bold), con la misma escala tipográfica nominal (`display`, `title-1/2/3`, `lead`, `body`, `secondary`, `label`, `button`, `counter`, `amount`) y variantes mobile; los pesos intermedios que traía Onest (600, 620, 650) se remapearon a 500 o 700. `--font-mono` sigue reservada exclusivamente para códigos de constancias.
- **Modo oscuro habilitado (`OSCURO_HABILITADO = true`):** usa `@custom-variant dark (&:where([data-theme="dark"], [data-theme="dark"] *));` y redefine toda la paleta bajo `[data-theme="dark"]` (`canvas: #12141C`, `surface: #1B1E29`, etc.; el manual no define un modo oscuro, así que esos valores son una derivación documentada en el commit). Para evitar flash antes de hidratar, `app/layout.tsx` pinta `<html data-theme="light" suppressHydrationWarning>` e inyecta en `<head>` el script síncrono `SCRIPT_APARIENCIA` (`lib/apariencia.ts`), que lee `localStorage["lex-apariencia"]` (`"sistema" | "claro" | "oscuro"`) o `prefers-color-scheme: dark`. En runtime se controla con `useApariencia` y `ControlApariencia`.
- **Primitivas propias (`components/ds/` + `useDialogoModal`):** sin librerías de UI externas. Diálogos (`Dialogo`), hojas (`Hoja`) y cajón (`Cajon`) se construyen sobre `<dialog>.showModal()` nativo con transiciones coordinadas por `data-oculto` / `data-cerrando` y bloqueo de scroll en `lib/useDialogoModal.ts`.

### 7.8 Calidad, lint y pruebas

- **Lint:** `npm run lint` ejecuta `eslint` según `eslint.config.mjs`, que extiende `eslint-config-next/core-web-vitals` y `eslint-config-next/typescript`.
- **Pruebas unitarias:** no hay suite unitaria (ni Jest ni Vitest).
- **Suite E2E y regresión visual (`frontend/e2e/`):** agregada sobre Playwright (`@playwright/test`) con tres comandos en `package.json`: `test:e2e`, `test:e2e:update` y `test:e2e:real`.
  - **Por qué `e2e/mock-server.mjs` en lugar de `page.route()`:** porque gran parte de las rutas públicas (`/`, `/servicios/[id]`, `/practicas`, `/practicas/[id]`, `/estudiantes/[id]`) son Server Components cuyo `fetch` corre en el servidor de Next.js y no pasa por el navegador. Como `NEXT_PUBLIC_API_URL` se hornea en **build-time**, `e2e/scripts/run-visual.mjs` ejecuta `next build` apuntando al mock-server (`http://localhost:3391`) y luego levanta Playwright contra `next start -p 3302`.
  - **Cobertura (`e2e/tests/`):** 4 proyectos (`mobile-light` y `mobile-dark` a 390×844; `desktop-light` y `desktop-dark` a 1440×900). `smoke.spec.ts` recorre rutas públicas, login y panel autenticado contra fixtures en `e2e/fixtures/*.json`; `visual-publico.spec.ts` y `visual-panel.spec.ts` comparan **76 capturas PNG base** (~10.4 MB, versionadas en el repo para Windows, con `maxDiffPixelRatio: 0.02` y `animations: "disabled"`). `e2e/utils/session.ts` inyecta las cookies de sesión para dos cuentas demo (`sofia` estudiante+cliente y `diego` cliente), quedando fuera Agencia, Admin, `/panel/trabajos/[id]` y los flujos `/contratar-*`.
  - **Modo real (`test:e2e:real`):** `run-real.mjs` compila con `.env.local` real y ejecuta `smoke-real.spec.ts` (navegación GET de solo lectura y login real contra `http://localhost:5156`, sin capturas).
  - **Estado operativo:** `e2e/README.md` documenta que el job de CI (`frontend-e2e`) es todavía una propuesta no creada en `.github/workflows/` (hoy solo existe `backend-tests.yml`) y que las capturas actuales son `*-win32.png`. Por otro lado, `axe-core` figura en `devDependencies` de `package.json`, pero **no se importa en ningún archivo** de `e2e/` ni del resto de `frontend/` **[sin razón documentada]**. *(Nota de auditoría: en esta revisión de solo lectura no se ejecutaron `npm run lint`, `npm run build` ni `npm run test:e2e`)*.

> **⚠ inconsistencia menor:** `e2e/README.md` menciona «las 21 rutas del frontend», aunque en `main` hay 23 rutas (`page.tsx`).
---

## 8 — Frontend: capa `lib/`

Regla general ampliada tras el rediseño: `lib/` pasó de 15 a **24 archivos**. Además de `api.ts` y `session.ts`, incorpora infraestructura transversal (`apariencia.ts`, `navegacion.ts`, `fechas.ts`, `pendientes.ts`), tres hooks reutilizables (`useAhora.ts`, `useApariencia.ts`, `useDialogoModal.ts`) y dos dominios nuevos (`practicas.ts` y `verificaciones.ts`).

### 8.1 `api.ts` (100 líneas)

- **Exporta:** `ApiError` (con `status`), `apiFetch<T>(path, options)`.
- **Responsabilidades:** URL base desde `NEXT_PUBLIC_API_URL` (fallback `http://localhost:5156`), `Content-Type: application/json`, `Authorization: Bearer` cuando `auth !== false`, resolución de token en cliente (`document.cookie`) **y** servidor (`await import("next/headers")`), normalización de errores, manejo de 204 y cuerpo vacío.
- **Normalización de errores** (`extractErrorMessage`): reconoce `{ error }` (dominio), `{ errors: { Campo: [...] } }` (ProblemDetails de ASP.NET), `title` y `message`. Devuelve siempre un string mostrable.

### 8.2 `session.ts` (125 líneas)

- **Tipos:** `Rol` (`"Cliente" | "Estudiante" | "Agencia" | "Admin"`), `Usuario`, `AuthResponse`.
- **Funciones:** `getToken`, `getStoredUser`, `saveSession`, `saveIdentidad`, `getStoredIdentidad<T>`, `saveVista`, `getStoredVista`, `clearSession`.
- **Nota:** `saveIdentidad` sigue recibiendo `unknown` a propósito para no acoplar `session.ts` al tipo `Identidad` y evitar un ciclo de imports con `perfil.ts`. `saveVista` y `getStoredVista` persisten la cookie `lex_vista` heredada del sistema de vistas (§7.4).

### 8.3 Apariencia, navegación, fechas y hooks transversales

| Archivo | LOC | C/S | Qué exporta / responsabilidad |
|---|---|---|---|
| `apariencia.ts` | 26 | Server | `Apariencia`, `OSCURO_HABILITADO = true`, `OPCIONES_APARIENCIA`, claves `localStorage`/evento y `SCRIPT_APARIENCIA` para `<head>` |
| `navegacion.ts` | 104 | Server | `NAV_PUBLICA`, `seccionesDe(roles, identidad)`, `iniciales()`, `credencialCorta()`, `esItemActual()` (compartido por `Navbar` y `Lateral`) |
| `fechas.ts` | 22 | Server | `relojAR(utcIso)` y `formatFechaHoraCortaAR(utcIso)` en UTC-3 fijo sin doble corrimiento |
| `pendientes.ts` | 98 | Client | Store `useSyncExternalStore` + caché 30 s + deduplicación sobre `/api/trabajos/mios`; expone `teToca()`, `cargarPendientes()`, `usePendientes()` |
| `useAhora.ts` | 30 | Client | Reloj reactivo que refresca el timestamp (`Date.now()`) cada 60 s para ocultar o marcar turnos vencidos en UI |
| `useApariencia.ts` | 59 | Client | `useApariencia()` sobre `useSyncExternalStore` escuchando cambios de `localStorage` y `prefers-color-scheme` |
| `useDialogoModal.ts` | 136 | Client | Hook sobre `<dialog>.showModal()` con transición de entrada/salida (`data-oculto` / `data-cerrando`), Escape, backdrop click y bloqueo de scroll (`scrollbar-gutter`) |

### 8.4 Dominios

| Archivo | LOC | Tipos principales | Endpoints que consume |
|---|---|---|---|
| `perfil.ts` | 106 | `Identidad`, `Vista` *(legado)*, `Carrera`, `CarreraEstudiante`, `ActivarEstudianteInput` (`documentoComprobante?`) | `GET /api/perfil/yo`, `POST /api/perfil/activar-estudiante`, `GET /api/catalogo/carreras` |
| `servicios.ts` | 311 | `TipoServicio`, `ServicioResponse` (suma `credencial?`, `supervisor?`), `ServicioDetalleResponse`, `Detalle{PC,Clase,Salud}` (`tema?`, `condiciones?`), `PaginacionResponse<T>` | `GET /api/servicios`, `GET /{id}`, `GET /api/servicios/mios`, POST/PUT/DELETE de las 3 verticales |
| `trabajos.ts` | 241 | `EstadoTrabajo` (7), `TrabajoResponse`, `DetalleTrabajo*`, `HistorialEstadoResponse` *(los metadatos de estado migraron a `components/trabajo/estado.ts`)* | `GET /mios`, `GET /{id}`, `/historial`, contratación ×3, 6 transiciones, `POST /consentimiento` |
| `transicionesTrabajo.ts` | 121 | `AccionTrabajo`, `RolEnTrabajo`, `ACCIONES_META`, `accionesDisponibles()` | ninguno — **espeja la state machine del backend en el cliente** |
| `pacientes.ts` | 59 | `TipoPaciente`, `PacienteResponse`, `CrearPaciente{Humano,Animal}Request` | `GET /api/pacientes`, `POST /api/pacientes` |
| `portafolio.ts` | 34 | `Portafolio`, `CarreraPortafolio`, `EstadoVerificacion` | `GET /api/estudiantes/{id}/portafolio` |
| `catalogo.ts` | 65 | `CarreraResponse`, `CatalogoServicioResponse`, `ProfesionalSupervisorResponse` | los 4 de `/api/catalogo` |
| `disponibilidad.ts` | 76 | `DiaSemana`, `BloqueDisponibilidadResponse`, `DIAS_SEMANA` | los 5 de `/api/disponibilidad` |
| `turnos.ts` | 118 | `EstadoTurno`, `TurnoResponse`, `SlotDisponibleResponse` | `GET /api/disponibilidad/estudiante/{id}`, `GET /api/turnos/disponibles/estudiante/{id}` |
| `sesiones.ts` | 44 | `EstadoSesion`, `SesionResponse` *(los badges migraron a `EstadoSesionBadge.tsx`)* | `GET /api/sesiones/trabajo/{id}`, `POST /api/sesiones/{id}/realizar`, `/no-asistio` |
| `pagos.ts` | 90 | `EstadoPago` (5), `TipoMovimientoPago` (5), `PagoDetalleResponse` | `GET /api/pagos/trabajo/{id}` (con normalización tolerante) y cálculo de progreso |
| `resenas.ts` | 49 | `ResenaResponse`, `CrearResenaRequest` | `GET /api/resenas/trabajo/{id}`, `GET /api/resenas/estudiante/{id}`, `POST /api/resenas/trabajo/{id}` |
| `practicas.ts` | 278 | `EstadoPractica` (5), `MateriaDto`, `PracticaPublica`, `PracticaDetalle`, `InscripcionMia`, `Constancia`, `ConstanciaPublica` | `GET /api/materias`, `GET /api/materias/habilitadas`, `GET /api/practicas/disponibles`, `/{id}`, `/mias`, `POST /api/practicas`, `/{id}/inscribir`, `/{id}/cancelar`, `/{id}/asistencia`, `/{id}/constancia`, `GET /api/inscripciones/mias`, `POST /api/inscripciones/{id}/cancelar`, `GET /api/constancias/{codigo}` |
| `verificaciones.ts` | 56 | `VerificacionPendiente`, `EstadoVerificacion` | `GET /api/admin/verificaciones/pendientes`, `POST /api/admin/verificaciones/{estudianteId}/{carreraId}/aprobar`, `/rechazar` |
| `admin.ts` | 27 | `IngresosAdminResponse`, `IngresosPorVertical` | `GET /api/admin/ingresos` |

### 8.5 Patrones transversales y redundancias

- **Type guards en vez de casts** para el polimorfismo TPT: `esProyectoCerrado(s)`, `esClase(s)`, `esSalud(s)` en `servicios.ts`, y sus equivalentes en `trabajos.ts`. El discriminante es `tipo`.
- **Diccionarios `*_META` movidos en parte a UI:** `ACCIONES_META` permanece en `transicionesTrabajo.ts`, `DIAS_SEMANA` en `disponibilidad.ts` y `ESTADO_PRACTICA` / `TIPO_PACIENTE_PRACTICA` en `practicas.ts`; en cambio, las etiquetas y tonos visuales de `EstadoTrabajo` y `EstadoSesion` salieron de `lib/` hacia `components/trabajo/estado.ts` (`ESTADO_TRABAJO`) y `components/EstadoSesionBadge.tsx` para mantener tokens de diseño en `components/`.
- **`transicionesTrabajo.ts` duplica la state machine del backend**, y ahora también `lib/pendientes.ts` (`teToca()`) replica qué estados esperan acción de qué rol. Si el backend agrega una transición o cambia cuándo actúa cada parte, deben actualizarse juntos.
- **Formateo de moneda:** `formatPrecio()` sigue en `lib/servicios.ts` usando `Intl.NumberFormat("es-AR", { maximumFractionDigits: 0 })`.
- **Redundancias reales:**
  - `listarCarreras` sigue duplicada en `perfil.ts` (con normalización tolerante de shape) y en `catalogo.ts` (tipada estricta), ambas pegando a `GET /api/catalogo/carreras`.
  - El tipo `EstadoVerificacion` (`"Pendiente" | "Verificado" | "Rechazado"`) está definido por separado en `perfil.ts`, `portafolio.ts` y `verificaciones.ts`.
  - La lógica de formateo de fechas AR está repartida entre `lib/fechas.ts`, `lib/practicas.ts`, `components/SelectorSlots.tsx`, `app/panel/practicas/page.tsx`, `components/panel/Inicio.tsx` y `lib/servicios.ts` (`formatFecha` sin `timeZone`, ver §7.6).

---

## 9 — Frontend: páginas y rutas

**23 páginas** (`page.tsx`) + **4 archivos especiales raíz** (`layout.tsx`, `error.tsx`, `loading.tsx`, `not-found.tsx`) + **1 layout anidado** (`app/panel/layout.tsx`) + **1 loading de ruta** (`app/servicios/[id]/loading.tsx`) + **6 componentes/formularios locales**.

### 9.1 Públicas

| Archivo | URL | Tipo | Qué muestra | Consume | Componentes clave |
|---|---|---|---|---|---|
| `app/page.tsx` | `/` | **Server** | Catálogo con hero, filtros por vertical, paginación y `<Suspense>` | `GET /api/servicios` | `HeroPublico`, `FiltrosVertical`, `ServiceCard`, `Paginacion` |
| `app/servicios/[id]/page.tsx` | `/servicios/[id]` | **Server** | Breadcrumb, ficha del servicio, preconsulta de agenda, aside y hoja mobile | `GET /api/servicios/{id}`, `GET /api/disponibilidad/estudiante/{id}` | `ServicioDetalle` (server), `AsideContratacion` / `HojaContratacion` (client) |
| `app/estudiantes/[id]/page.tsx` | `/estudiantes/[id]` | **Server** | Portafolio: carnets de carreras verificadas, bio, trabajos completados, servicios, reseñas | `GET /api/estudiantes/{id}/portafolio` | `Carnet`, `ServiceCard`, `ResenasList`, `StarsRow` |
| `app/practicas/page.tsx` | `/practicas` | **Server** | Banco de Turnos: turnos sin costo agrupados por día, filtros GET por carrera/paciente/fechas y guía informativa | `GET /api/practicas/disponibles`, `GET /api/materias` | `FiltrosBanco`, `TurnoBanco`, `VacioBanco`, `ComoFuncionaBanco`, `ComparacionBanco` |
| `app/practicas/[id]/page.tsx` | `/practicas/[id]` | **Server** | Ficha de turno del Banco: requisitos previos, horario, lugar, carnet, supervisión de cátedra e inscripción | `GET /api/practicas/{id}` (con token opcional) | `ListaDatos`, `Carnet`, `AsideInscripcion` / `HojaInscripcion` (client) |
| `app/constancias/page.tsx` | `/constancias` | **Server** | Verificador público de constancias del Banco por código; redirige si llega `?codigo=` | — (redirect server) | `FormularioCodigo` (server) |
| `app/constancias/[codigo]/page.tsx` | `/constancias/[codigo]` | **Server** | Resultado de autenticidad de la constancia (sin datos del paciente) o estado no encontrado | `GET /api/constancias/{codigo}` | `Chip`, `Tesela`, `Definiciones`, `FormularioCodigo` |
| `app/login/page.tsx` | `/login` | **Server** | Marco de acceso + login con `?volver=` validado por `rutaSegura()` | `POST /api/auth/login`, `GET /api/perfil/yo` (desde `FormularioLogin`) | `MarcoAcceso`, `FormularioLogin` (client) |
| `app/registro/page.tsx` | `/registro` | **Server** | Registro con tabs Cliente/Agencia, toggle Particular/Empresa y banner `?como=estudiante` | `POST /api/auth/register`, `GET /api/perfil/yo` (desde `FormularioRegistro`) | `MarcoAcceso`, `FormularioRegistro` (client) |

**Patrón server/client y degradación progresiva:** todas las fichas (`/servicios/[id]`, `/practicas/[id]`, `/estudiantes/[id]`, `/constancias/[codigo]`) manejan 404 llamando a `notFound()` tras capturar `ApiError` con `status === 404` (y exportan `generateMetadata` con OpenGraph). En `/practicas` y `/constancias`, los formularios usan `<form method="get">` plano para que la navegación por filtros o código funcione sin JavaScript y sea compartible por URL.

### 9.2 Contratación

| Archivo | URL | Tipo | Guard | Qué hace |
|---|---|---|---|---|
| `app/servicios/[id]/contratar-clase/page.tsx` | `/servicios/[id]/contratar-clase` | Client | `RequireRole roles={["Cliente"]} vista="Cliente"` | Selección de 1 o N slots (según paquete) + confirmación |
| `app/servicios/[id]/contratar-salud/page.tsx` | `/servicios/[id]/contratar-salud` | Client | ídem | Paciente (elegir o crear) + 1 slot + firma de consentimiento |

La contratación de `ProyectoCerrado` no tiene página propia: se dispara desde `AsideContratacion` / `HojaContratacion` (`PanelContratacion.tsx`) dentro de la ficha `/servicios/[id]`, porque no requiere elegir fecha ni paciente.

El flujo de Salud sigue siendo el más largo del frontend: selecciona o crea paciente (`PacienteForm`), elige un slot (`SelectorSlots`), muestra el texto informativo (`ConsentimientoTexto`), pide aceptar la casilla y **encadena dos llamadas**: `contratarSalud()` seguida de `firmarConsentimiento()` (aunque si la firma falla en el segundo paso, el trabajo igual se crea y redirige con aviso de error, pudiendo firmarse luego desde `/panel/trabajos/[id]`).

### 9.3 Panel autenticado

Todas las rutas bajo `/panel/*` comparten `app/panel/layout.tsx`, que envuelve la página en `<RequireRole roles={["Estudiante", "Cliente", "Agencia", "Admin"]}>`, monta `Lateral` en escritorio (`lg:`) y `BarraTemporal` en mobile (`< lg`). Cada subpágina conserva además su propio `<RequireRole>` específico.

| Archivo | URL | Guard propio | Qué muestra | Consume |
|---|---|---|---|---|
| `panel/page.tsx` | `/panel` | *(hereda layout)* | **Inicio:** verificación/CTA activar estudiante, «Próximo paso» (pendientes), resumen de servicios/agenda/turnos y accesos rápidos | `portafolio`, `pendientes` (`/trabajos/mios`), `servicios`, `disponibilidad`, `practicas` |
| `panel/servicios/page.tsx` | `/panel/servicios` | Estudiante | Gestión de servicios ×3 verticales, alta/edición en `HojaFormulario`, activar/desactivar y link al portafolio | `servicios/mios`, `portafolio`, `catalogo`, CRUD ×3 verticales |
| `panel/disponibilidad/page.tsx` | `/panel/disponibilidad` | Estudiante | Bloques semanales agrupados por día con borrado inline y alta/edición en hoja | los 5 de `/api/disponibilidad` |
| `panel/trabajos/page.tsx` | `/panel/trabajos` | Cliente + Estudiante | Listado agrupado por urgencia («Te toca», «En marcha», «Terminados»), filtrable por `?como=` y `?estado=` | `GET /api/trabajos/mios` |
| `panel/trabajos/[id]/page.tsx` | `/panel/trabajos/[id]` | Cliente + Estudiante | Detalle completo: progreso, próximo paso (`AccionesTrabajo` / `FirmarConsentimiento`), detalle por vertical, `SesionesLista`, `PagoProgreso`, `HistorialTrabajo`, `ResenasTrabajo` | `trabajos/{id}`, `historial`, `sesiones`, `pagos`, `resenas` |
| `panel/practicas/page.tsx` | `/panel/practicas` | Estudiante | **Turnos que publico:** alta en `PublicarPracticaForm`, turnos por estado, cancelar turno/inscripción, registrar asistencia y abrir `ConstanciaModal` | `practicas/mias`, `materias/habilitadas`, POST/cancelar/asistencia/constancia |
| `panel/inscripciones/page.tsx` | `/panel/inscripciones` | Cliente | **Mis turnos del Banco:** inscripciones ordenadas (próximos/pasados/cancelados), cancelar inscripción y ver `ConstanciaModal` | `GET /api/inscripciones/mias`, `cancelarInscripcion`, `obtenerConstancia` |
| `panel/pacientes/page.tsx` | `/panel/pacientes` | Cliente | **Personas y mascotas:** listado de `PacienteCard` + alta en `PacienteForm` | `GET/POST /api/pacientes` |
| `panel/perfil/page.tsx` | `/panel/perfil` | Estudiante | **Perfil y verificación:** credencial por carrera, estado de verificación (`Pendiente`/`Verificado`/`Rechazado`) con motivo de rechazo, años, bio y acceso al portafolio público | `GET /api/estudiantes/{id}/portafolio` |
| `panel/agencia/page.tsx` | `/panel/agencia` | Agencia | Tarjeta con acceso a la vidriera `/` y tarjeta informativa de gestión corporativa (**«Próximamente»**) | ninguno |
| `panel/admin/page.tsx` | `/panel/admin` | **Admin** | Ingresos de la plataforma: 3 métricas + tabla por vertical | `GET /api/admin/ingresos` |
| `panel/admin/verificaciones/page.tsx` | `/panel/admin/verificaciones` | **Admin** | **Bandeja de verificaciones:** cola de `EstudianteCarrera` pendientes con link al comprobante y aprobar/rechazar (con motivo obligatorio en modal) | `GET /api/admin/verificaciones/pendientes`, `POST .../aprobar`, `/rechazar` |

### 9.4 Archivos especiales

| Archivo | Tipo | Rol |
|---|---|---|
| `app/layout.tsx` | Server | Root: fuente `Poppins`, `SCRIPT_APARIENCIA` en `<head>`, link «Saltar al contenido», `AuthProvider`, `MenuProvider`, `Navbar`, `<main id="contenido">` y `Pie` |
| `app/error.tsx` | Client | Error boundary global (obligatoriamente client en Next) |
| `app/loading.tsx` | Server | Skeleton global |
| `app/not-found.tsx` | Server | 404 global |
| `app/panel/layout.tsx` | Server | Marco compartido de `/panel/*` (`RequireRole` + `Lateral` + `BarraTemporal`) |
| `app/servicios/[id]/loading.tsx` | Server | Skeleton específico de la ficha de servicio |
---

## 10 — Frontend: componentes

**77 archivos bajo `components/`** (`70` `.tsx` + `7` `.ts` de utilidades/estado), todos escritos a mano sin librerías externas, más **6 componentes locales** alojados junto a sus páginas en `app/`.

En relación con el inventario previo al rediseño, se eliminaron `LinkedInButton` (el stub sin backend), `ServiceCover` (reemplazado por `ds/Portada`), `TipoBadge` (reemplazado por `ds/Chip` / `ChipVertical`), `EstadoBadge` (reemplazado por `ds/Chip` / `ChipEstadoTrabajo`) y `ViewSwitcher` (eliminado por D2).

### 10.1 Sistema de diseño y primitivas (`components/ds/` y raíz UI)

| Componente | LOC | C/S | Propósito |
|---|---|---|---|
| `ds/Aviso.tsx` | 46 | Server | `Aviso` con tonos `ok`, `warn`, `danger`, `info`, `neutro` y slot de acciones |
| `ds/Chip.tsx` | 84 | Server | `Chip`, `Contador`, `ChipVertical` (3 verticales) y `ChipEstadoTrabajo` (7 estados) |
| `ds/Credencial.tsx` | 154 | Server | `Sello`, `Carnet`, `CredencialCompacta`, `SupervisorCompacto`, `carreraCorta`, `institucionCorta`, `carreraYAnio` |
| `ds/Dialogo.tsx` | 56 | Client | Modal accesible sobre `<dialog>` + `useDialogoModal` |
| `ds/Estados.tsx` | 59 | Server | `Cargando`, `Esqueleto` y `Vacio` compartidos |
| `ds/Hoja.tsx` | 64 | Client | `Hoja` (bottom-sheet mobile sobre `<dialog>`) y `HojaAsomada` (barra fija inferior con CTA) |
| `ds/Lista.tsx` | 91 | Server | `Tesela`, `Grupo` y `Fila` (listas agrupadas del panel y detalle) |
| `ds/Portada.tsx` | 137 | Server | `Portada` y `PortadaMini` (imagen o gradiente/motivo por vertical con inicial/ícono) |
| `ds/Precio.tsx` | 40 | Server | `Precio` (monto ARS + unidad) y `SinCosto` (para Banco de Turnos) |
| `ds/Riel.tsx` | 147 | Server | `Riel` (stepper horizontal/vertical de estados) y `RielPagoProtegido` |
| `ds/Toast.tsx` | 62 | Client | Aviso flotante efímero con `role="status"` y cierre automático |
| `Boton.tsx` | 83 | Server | `Boton` y `clasesBoton` (variantes `fuerte`, `primario`, `secundario`, `tonal`, `fantasma`, `texto`, `peligro`) |
| `Icono.tsx` | 72 | Server | Mapa tipado `NombreIcono` de iconos SVG inline (`24×24`) |
| `ui.tsx` | 108 | Server | `Input`, `Textarea`, `Select`, `Field`, `SubmitButton`, `ErrorAlert` |
| `Pie.tsx` | 37 | Server | Footer general con enlaces a catálogo, Banco de Turnos y verificador de constancias |

### 10.2 Layout, navegación y protección

| Componente | LOC | C/S | Propósito | Props clave |
|---|---|---|---|---|
| `Navbar.tsx` | 305 | Client | Encabezado sticky, links públicos desktop, botón de cuenta/menú con contador de pendientes y `Cajon` | — (lee `useAuth`, `useMenu`, `usePendientes`) |
| `Cajon.tsx` | 52 | Client | Drawer lateral derecho accesible sobre `<dialog>` + `useDialogoModal` | `abierto`, `onCerrar`, `etiqueta`, `cabecera` |
| `BarraInferior.tsx` | 112 | Client | Barra fija mobile (4 pestañas: Inicio, Explorar, Trabajos con badge, Menú); se oculta en fichas y flujos | `menuAbierto`, `abrirMenu` |
| `ControlApariencia.tsx` | 39 | Client | Selector de tema `Sistema / Claro / Oscuro` dentro del cajón | — (lee `useApariencia`) |
| `RequireRole.tsx` | 87 | Client | Guard de rutas por rol, redirect a `/login?volver=` y sincronización heredada de `vista` | `roles: Rol[]`, `vista?: Vista` |
| `panel/Lateral.tsx` | 142 | Client | Sidebar fijo de escritorio (`288 px`) dentro de `/panel`, comparte árbol `lib/navegacion.ts` | — |
| `panel/BarraTemporal.tsx` | 16 | Client | Wrapper temporal en `panel/layout.tsx` que conecta `BarraInferior` al botón del `Navbar` vía DOM | — |

### 10.3 Panel, inicio y verificación

| Archivo | LOC | C/S | Propósito |
|---|---|---|---|
| `panel/Inicio.tsx` | 502 | Client | Dashboard de `/panel`: estado de verificación, «Próximo paso», rieles de pendientes y resúmenes por rol (el archivo más grande de `components/`) |
| `panel/Perfil.tsx` | 159 | Client | Vista de `/panel/perfil`: carnets por carrera, estado de verificación y link al portafolio |
| `panel/HojaFormulario.tsx` | 158 | Client | Wrapper de formulario dentro de modal/hoja con scroll, header y footer sticky |
| `panel/Reintentar.tsx` | 38 | Client | `ErrorDeCarga`: `Aviso` de error con botón Reintentar homogéneo |
| `panel/Verificacion.tsx` | 52 | Server | `TarjetaVerificacion` y `PieVerificacion` compartidas entre `Inicio` y `Perfil` |
| `panel/resumenes.ts` | 64 | Server | Constructores de subtítulos resumen para servicios, agenda y turnos |
| `panel/rieles.ts` | 58 | Server | Cálculo de pasos activos del `Riel` por `EstadoTrabajo` |
| `panel/useCarga.ts` | 69 | Client | Hook de carga/error/reintento indexado por clave |
| `ActivarEstudianteModal.tsx` | 194 | Client | Modal para activar el rol Estudiante cargando carrera, año y URL opcional de comprobante |

### 10.4 Catálogo público, portafolio y contratación

| Archivo | LOC | C/S | Propósito |
|---|---|---|---|
| `HeroPublico.tsx` | 120 | Server | Hero de la home con accesos por vertical, Banco de Turnos y CTA para estudiantes |
| `FiltrosVertical.tsx` | 44 | Server | Links de filtro por vertical (`urlCatalogo`) |
| `Paginacion.tsx` | 54 | Server | Controles `Anterior / Siguiente` por links conservando filtro |
| `ServiceCard.tsx` | 64 | Server | Tarjeta de servicio (`Portada`, `ChipVertical`, `RatingBadge`, `Precio`) |
| `ResenasList.tsx` | 36 | Server | Lista de reseñas del portafolio público |
| `Stars.tsx` | 76 | Client | `RatingBadge`, `StarsRow` y `StarsInput` interactivo (1–5) |
| `publico/Acceso.tsx` | 35 | Server | `MarcoAcceso` y `rutaSegura()` para `/login` y `/registro` |
| `publico/Datos.tsx` | 116 | Server | `ListaDatos`, `Definiciones` y `datosDe()` para fichas de servicio y constancia |
| `publico/EsqueletoServicio.tsx` | 30 | Server | `CLASES_GRILLA` y `EsqueletoGrilla` compartidos por `/` y `/servicios/[id]/loading.tsx` |
| `publico/FlujoContratar.tsx` | 111 | Server | Marco común de `contratar-clase` y `contratar-salud` (`Paso`, `ResumenContratacion`, `faltante()`) |
| `publico/TeselaAccion.tsx` | 34 | Server | Tarjeta de acceso rápido de acción |
| `publico/TeselaEstudiante.tsx` | 45 | Client | Tarjeta de acceso al portafolio desde ficha |
| `publico/agenda.ts` | 40 | Server | `textoAgenda(bloques)`: resume bloques semanales en texto legible |
| `publico/presentacion.ts` | 81 | Server | `VERTICALES`, `formatCalificacion()`, `credencialCompacta()`, `unidadDe()` |

Además viven en `app/servicios/[id]/`: `ServicioDetalle.tsx` (196 LOC, Server) y `PanelContratacion.tsx` (222 LOC, Client — exporta `AsideContratacion` y `HojaContratacion`).

### 10.5 Servicios, agenda y pacientes

| Componente | LOC | C/S | Propósito |
|---|---|---|---|
| `SelectorVertical.tsx` | 94 | Client | Paso previo a publicar servicio: consulta catálogo permitido por carrera/año |
| `ServicioFormProyectoCerrado.tsx` | 311 | Client | Alta/edición de ProyectoCerrado con catálogo cerrado; también exporta `FormShell` y `DetalleCatalogo` |
| `ServicioFormClase.tsx` | 245 | Client | Alta/edición de Clase (texto libre + paquete) |
| `ServicioFormSalud.tsx` | 282 | Client | Alta/edición de Salud (catálogo + supervisor matriculado) |
| `SelectorSlots.tsx` | 265 | Client | Calendario semanal de slots libres con `date-fns` y aritmética AR tz-segura |
| `BloqueDisponibilidadForm.tsx` | 111 | Client | Alta/edición de bloque horario semanal dentro de `HojaFormulario` |
| `DiaSection.tsx` | 106 | Client | Agrupador de bloques por día con confirmación de borrado inline |
| `PacienteCard.tsx` | 95 | Server | Card de paciente Humano o Animal (fecha nacimiento en UTC) |
| `PacienteForm.tsx` | 265 | Client | Alta de paciente (Persona/Mascota) en `Dialogo` |
| `ConsentimientoTexto.tsx` | 43 | Server | Texto informativo del consentimiento informado para Salud |

### 10.6 Trabajos, sesiones, pagos y reseñas

| Archivo | LOC | C/S | Propósito |
|---|---|---|---|
| `TrabajoCard.tsx` | 116 | Client | Card en la grilla de trabajos; resalta cuándo te toca actuar |
| `AccionesTrabajo.tsx` | 252 | Client | Botones de transición según `accionesDisponibles()` + diálogo de confirmación y motivo |
| `DetalleProyectoCerrado.tsx` | 25 | Server | Plazo, revisiones usadas y formato de entrega |
| `DetalleClase.tsx` | 27 | Server | Materia, nivel, modalidad y sesiones |
| `DetalleSalud.tsx` | 210 | Client | Práctica, paciente, estado del consentimiento y `FirmarConsentimiento` modal |
| `SesionesLista.tsx` | 289 | Client | Lista de sesiones con marcar `Realizada` / `NoAsistio` y fechas vía `lib/fechas.ts` |
| `EstadoSesionBadge.tsx` | 21 | Server | Badge de estado de sesión usando `ds/Chip` |
| `PagoProgreso.tsx` | 262 | Client | Progreso de liberación del escrow y libro de movimientos |
| `HistorialTrabajo.tsx` | 72 | Client | Timeline de transiciones de estado |
| `ResenasTrabajo.tsx` | 208 | Client | Calificación (`StarsInput`) + reseñas del trabajo |
| `trabajo/Datos.tsx` | 19 | Server | `Datos` / `Dato` (pares ícono + rótulo + valor) |
| `trabajo/errores.ts` | 12 | Server | `mensajeDeError()` uniforme sobre `ApiError` |
| `trabajo/estado.ts` | 193 | Server | `ESTADO_TRABAJO`, agrupación por urgencia (`teToca`, `enMarcha`, `terminados`) y `rolEn()` |
| `trabajo/FiltroEstado.tsx` | 178 | Client | Chips/select de filtro por `EstadoTrabajo` |
| `trabajo/Pagina.tsx` | 59 | Server | `Pagina`, `EncabezadoPagina` y `TituloSeccion` del panel |

### 10.7 Banco de Turnos (`components/practicas/`)

| Archivo | LOC | C/S | Propósito |
|---|---|---|---|
| `practicas/Badges.tsx` | 57 | Server | `SinCostoBadge`, `TipoPacienteBadge`, `EstadoPracticaBadge` |
| `practicas/ConstanciaModal.tsx` | 91 | Client | Modal con código verificable de la constancia, copia rápida y link a `/constancias/[codigo]` |
| `practicas/FiltrosBanco.tsx` | 111 | Client | Formulario GET de filtros (carrera, tipo de paciente, desde/hasta) y toggle mobile |
| `practicas/InfoBanco.tsx` | 67 | Server | `ComoFuncionaBanco` y `ComparacionBanco` (sin costo vs arancelado) |
| `practicas/PracticaCard.tsx` | 81 | Server | `TurnoBanco` (fila de turno público), `claveDia` y `diaDeTurno` |
| `practicas/PublicarPracticaForm.tsx` | 219 | Client | Alta de turno en `HojaFormulario` usando `materias/habilitadas` |
| `practicas/VacioBanco.tsx` | 72 | Client | Estado vacío de `/practicas` con CTA contextual según rol (`useAuth`) |

Además, en `app/practicas/[id]/InscripcionPanel.tsx` (264 LOC, Client) viven `AsideInscripcion` y `HojaInscripcion` para elegir/crear paciente compatible, aceptar requisitos previos e inscribirse sin costo.

---

## 11 — Funcionalidades por rol

### 11.1 Estudiante

| Puede | Cómo | Estado |
|---|---|---|
| Activarse desde cuenta de cliente particular | `/panel` → modal | ✅ |
| Vincularse a una carrera, con comprobante opcional | en la activación (`documentoComprobante`, link http/https) | ✅ queda `Pendiente`. El campo de comprobante es **nuevo** desde julio |
| **Ser verificado** | bandeja de Admin (`/panel/admin/verificaciones`) | ✅ **RESUELTO** — antes ❌ no implementado (§12, §15.2) |
| Publicar ProyectoCerrado | catálogo cerrado + año mínimo | ✅ |
| Publicar Clase | texto libre + paquete | ✅ |
| Publicar Salud | catálogo + supervisor matriculado | ✅ |
| Editar / dar de baja servicios | baja lógica | ✅ |
| Gestionar disponibilidad semanal | `/panel/disponibilidad` | ✅ |
| Ver trabajos contratados | `/panel/trabajos` | ✅ |
| Aceptar / iniciar / entregar | state machine | ✅ |
| Cancelar / disputar | ambas partes | ✅ |
| Marcar sesión Realizada / NoAsistió | libera fracción del pago | ✅ |
| Cancelar un turno | con cascada | ✅ |
| Ver progreso de pago | `PagoProgreso` | ✅ |
| Recibir reseñas | — | ✅ |
| **Responder reseñas** | — | ❌ **sigue sin existir** (§15.6, sin cambios) |
| Ver su portafolio público | `/estudiantes/{id}` | ✅ |
| **Publicar una práctica clínica** (Banco de Turnos) | `/panel/practicas`, exige materia habilitada de una carrera verificada | ✅ **nuevo** |
| **Registrar asistencia y emitir constancia** | `POST /api/practicas/{id}/asistencia` | ✅ **nuevo** |
| **Cancelar una práctica propia** | arrastra la inscripción vigente | ✅ **nuevo** |

### 11.2 Cliente

| Puede | Cómo | Estado |
|---|---|---|
| Registrarse Particular o Empresa | `/registro` | ✅ |
| Navegar el catálogo con filtros | `/` (Server Component) | ✅ |
| Ver portafolios | `/estudiantes/{id}` | ✅ |
| Contratar ProyectoCerrado | desde el detalle | ✅ |
| Contratar Clase con slots | `/servicios/{id}/contratar-clase` | ✅ |
| Contratar Salud con paciente | `/servicios/{id}/contratar-salud` | ✅ |
| Crear pacientes Humano/Animal | `/panel/pacientes` | ✅ |
| **Editar / eliminar pacientes** | — | ❌ **sigue sin backend**, sin cambios (§3.14) |
| Firmar consentimiento | en la contratación de Salud | ✅ |
| Ver trabajos contratados | `/panel/trabajos` | ✅ |
| Completar (solo PC) | bloqueado en Clase/Salud | ✅ |
| Cancelar / disputar | ambas partes | ✅ |
| Cancelar un turno | con cascada | ✅ |
| Dejar reseñas | solo trabajos Completados, una por trabajo | ✅ |
| Ver pagos y movimientos | `PagoProgreso` | ✅ |
| **Impugnar una sesión marcada** | — | ❌ solo vía Disputa del trabajo, sin cambios |
| **Inscribirse sin costo a una práctica** (Banco de Turnos) | `/practicas/{id}` → con un paciente propio | ✅ **nuevo** |
| **Ver sus turnos del Banco y cancelar la inscripción** | `/panel/inscripciones` | ✅ **nuevo** |
| **Verificar una constancia por código** | `/constancias/{codigo}`, público | ✅ **nuevo** |

### 11.3 Admin

| Puede | Estado |
|---|---|
| Ver ingresos con breakdown por vertical | ✅ `/panel/admin` — **ya tiene link en la navbar** (✅ RESUELTO, antes §15.3) |
| Cargar / resetear datos demo | ✅ vía API (`POST /api/demo/seed`), **sin UI**, sin cambios |
| **Verificar vínculos estudiante-carrera** | ✅ **RESUELTO** — `/panel/admin/verificaciones`, aprueba/rechaza con comprobante u observaciones obligatorias (antes ❌, §15.2) |
| **Resolver disputas** | ✅ **RESUELTO a nivel backend** (`POST /api/admin/trabajos/{id}/resolver-disputa`), pero **sin pantalla**: ningún componente del frontend lo invoca todavía, solo existe vía API y tests de integración (`tests/Lex.Api.Tests/Admin/ResolverDisputaTests.cs`) |
| **Ver todos los trabajos, no solo los propios** | ✅ **nuevo** — `GET /api/trabajos` ignora el filtro "solo lo mío" cuando el rol es Admin |
| **Gestionar el Banco de Turnos** (materias: alta, edición, activar/desactivar; ventana "por recordar") | ✅ **nuevo**, a nivel API; sin pantalla dedicada |
| **Gestionar canales y administrar colas** (plantones, suspensiones, por avisar) | ✅ compartido con `AdminFacultad` (§11.3-bis) |
| **Dar de alta y de baja cuentas de facultad** | ✅ **nuevo**, a nivel API (`/api/admin/facultad/usuarios`, §3.15-quinquies) |
| **Gestionar el catálogo cerrado** | ❌ sigue sin implementar (solo por seeder), sin cambios |
| **Emitir asientos de `Ajuste`** | ❌ el tipo sigue en el enum, sin implementación, sin cambios |
| **Gestionar usuarios / moderar** | ❌ no implementado, sin cambios |
| **Ver GMV / neto al estudiante** | ❌ el endpoint sigue sin exponerlo (§3.16, deuda conocida en `CLAUDE.md`) |

El rol Admin dejó de ser, en la práctica, "un dashboard de lectura de una sola pantalla": ahora aprueba verificaciones y resuelve disputas. Pero la resolución de disputas todavía no tiene pantalla, así que sigue dependiendo de alguien que sepa que el endpoint existe y lo llame a mano (o de Swagger).

### 11.3-bis AdminFacultad (nuevo, ODO-01)

Un admin a nivel de facultad, separado del Admin de LEX. La cuenta la crea un Admin (§3.15-quinquies).

| Acción | Admin | AdminFacultad | Cliente / Estudiante |
|---|---|---|---|
| Crear, editar, activar y desactivar canales | ✅ | ✅ | 403 |
| Ver canales inactivos (`incluirInactivos=true`) | ✅ | ✅ | el parámetro se ignora |
| Ver plantones, suspensiones y "por avisar" | ✅ | ✅ | 403 |
| Levantar una suspensión (queda registrado quién) | ✅ | ✅ | 403 |
| Verificar estudiantes | ✅ | 403 | 403 |
| Crear, editar, activar y desactivar materias | ✅ | 403 | 403 |
| Ver ingresos, resolver disputas, datos demo | ✅ | 403 | 403 |
| Gestionar cuentas de facultad | ✅ | 403 | 403 |
| Publicar, editar y cancelar clases de diagnóstico; ver inscriptos y marcar asistencia (ODO-02; pruebas en `Diagnosticos/`) | ✅ | ✅ | 403 (el cliente se inscribe, confirma y se da de baja) |
| Registrar el resultado del diagnóstico y ver la cola de derivaciones de un canal (ODO-03) | ✅ | ✅ | 403 (el cliente ve sus derivaciones) |

Cada fila tiene su prueba de integración en `tests/Lex.Api.Tests/Facultad/`.

### 11.4 Agencia

🔲 **Placeholder completo, sin cambios.** Puede registrarse, loguearse, tener la vista "Agencia" en el switcher y ver `/panel/agencia`, que sigue diciendo "próximamente" (ahora con la piel visual del rediseño, pero sin funcionalidad nueva). No hay backend, endpoints ni funcionalidad. Sigue teniendo prohibido activarse como estudiante.

---

## 12 — Qué falta por hacer

### 12.1 TODOs en el código: **cero, sin cambios**

```bash
grep -rn "TODO\|FIXME\|HACK\|XXX" backend --include="*.cs" | grep -v Migrations | grep -v obj | grep -v bin
grep -rn "TODO\|FIXME" frontend --include="*.tsx" --include="*.ts" | grep -v node_modules | grep -v .next
```

**Resultado: 3 falsos positivos en el backend, 0 en el frontend** (antes: 2 y 0).

| Archivo:línea | Texto | Veredicto |
|---|---|---|
| `Features/Demo/DemoService.cs:23` | "elimina **TODOS** los datos demo previos" | Palabra española, no marcador |
| `Features/Servicios/Shared/ServicioService.cs:53` | "necesita **TODOS** los servicios activos" | Ídem |
| `Features/Practicas/CodigoConstancia.cs:5` | código de constancia `LEX-XXXX-XXXX` | El patrón de ejemplo contiene la subcadena `XXX`; no es un marcador |

Sigue sin haber un solo `TODO`, `FIXME`, `HACK` ni `XXX` real en las ahora ~28.700 líneas de código del proyecto (backend + frontend, sin tests). La deuda sigue documentada en prosa en los README, no anotada en el código.

### 12.2 Deuda técnica identificada

| # | Deuda | Estado | Detalle |
|---|---|---|---|
| 1 | **`ParcialmenteLiberado` invisible en el panel admin** | 🔴 **sigue abierta** | §3.16 (sección de otro agente), §15.1. `PagoService.ObtenerIngresosLexAsync` (líneas 334-335) sigue filtrando solo `Liberado`/`Retenido`. Lo más urgente de la lista, sin cambios |
| 2 | **Sin workflow de verificación institucional** | ✅ **RESUELTA (parcialmente)** | §5.2, §15.2. Existe bandeja de Admin (commit `aca0ce1`) que aprueba/rechaza `EstudianteCarrera`; falta el convenio formal por facultad que describe `README_CATALOGO.md`, pero eso es un bloqueante institucional, no técnico |
| 3 | **Sin tests automatizados** | ✅ **RESUELTA (backend)** / 🟠 **parcial (frontend)** | Backend: 54 tests xUnit contra Postgres real (Testcontainers), con CI (`backend-tests.yml`). Frontend: suite Playwright (33 casos: smoke + regresión visual), pero no corre en ningún pipeline y no hay tests unitarios de componentes (§14.4) |
| 4 | **Enums viejos como int** | 🟠 abierta, consciente, sin cambios | `TipoCliente`, `EstadoVerificacion`, `EstadoSolicitud`, `EstadoPostulacion` — verificado: ninguno tiene `HasConversion<string>()` en `AppDbContext` |
| 5 | **`/panel/admin` sin link en navbar** | ✅ **RESUELTA** | §15.3. `lib/navegacion.ts` agrega una sección "Administración" cuando `roles.includes("Admin")`, con los dos links (`ingresos`, `verificaciones`) |
| 6 | **`listarCarreras` duplicada** | 🟡 **sigue abierta** | `perfil.ts:55` y `catalogo.ts:43` (§15.5), sin cambios |
| 7 | **State machine duplicada en el front** | 🟡 aceptada, sin cambios | `transicionesTrabajo.ts` sigue existiendo y debe cambiar junto al backend |
| 8 | **Protección de rutas solo client-side** | 🟡 aceptada, sin cambios | Sigue sin `middleware.ts` en `frontend/`. La barrera real sigue siendo el backend |
| 9 | **JWT en cookie no httpOnly** | 🟡 aceptada, documentada, sin cambios | `lib/session.ts` sigue reconociendo la limitación en su propio comentario |
| 10 | **Default `-infinity` en `pago.fecha_creacion`** | ✅ **RESUELTA**, sin cambios | Migración `AjusteDefaultFechaCreacion` sigue aplicada |
| 11 | **404 con status 200 en Server Components** | ✅ **sigue sin reproducirse** | `app/servicios/[id]/page.tsx` y `app/estudiantes/[id]/page.tsx` siguen capturando `ApiError` con status 404 y llamando a `notFound()` correctamente |
| 12 | **`lex_schema.sql` desalineado** | ⚠ **confirmado** (antes "requiere verificación") | §15.8. El archivo tiene 22 `CREATE TABLE`; el modelo actual tiene 38 entidades/tablas. No lo consume EF |
| 13 | **`estructura.txt` de ~26k líneas versionado** | 🟡 menor, sin cambios | Ahora 26.466 líneas exactas. Artefacto de trabajo en el repo |
| 14 | **`diagnostico-prototipo.md` / `diagnostico-frontend.md` obsoletos** | 🟡 menor — **no pude reverificar el contenido** | Ambos siguen listados en `.gitignore` y, al no estar versionados, no existen en este worktree de solo lectura. No puedo confirmar si siguen desactualizados o si alguien los actualizó/borró en la copia de trabajo real |

### 12.3 Funcionalidades no implementadas

| Funcionalidad | Estado / motivo documentado |
|---|---|
| **Integración Mercado Pago** | Sin cambios. No encontré ninguna referencia a Mercado Pago ni a otro proveedor de pagos en el código. `MovimientoPago.ReferenciaExterna` sigue reservado para el `payment_id` |
| **Verificación institucional formal** | ⚠ **cambió**: ya existe una bandeja operable de Admin (§12.2 #2). Sigue faltando el convenio con cada facultad (`README_CATALOGO.md`: reunión, revisión de catálogo, definición de supervisores, firma de acuerdo) — eso sigue siendo bloqueante institucional, no técnico |
| **Módulo Solicitudes** | ⏸ Sigue pausado desde 1.1, sin cambios: entra en tensión con el catálogo cerrado. Pendiente en el `CLAUDE.md` actual como "Próximo: 1.4" |
| **Sistema de agencias** | Placeholder, sin cambios. Sin diseño de producto todavía |
| **Panel admin ampliado** | ⚠ **cambió, parcial**: ya suma verificaciones y resolución de disputas. Sigue sin gestión de catálogo, de usuarios ni asientos de `Ajuste` |
| **Resolución de disputas por admin** | ✅ **RESUELTA a nivel de API** (commit `dab8ad6`); sin pantalla (§11.3) |
| **Reagendar turnos** | Sin cambios. Decisión explícita (`README_TURNOS.md`): cancelar y volver a agendar |
| **Impugnación de sesión por el cliente** | Sin cambios. El camino sigue siendo la Disputa del trabajo |
| **Edición y baja de pacientes** | Sin cambios. Sigue faltando el backend (solo POST y GET) |
| **Chat interno cliente-estudiante** | Sin cambios. No hay entidad ni endpoint |
| **Notificaciones por email** | Sin cambios: sin proveedor ni plantillas (no hay `SmtpClient`, `MailKit` ni similar en el repo). El Banco de Turnos sí agrega un gancho de solo-lectura para esto: `GET /api/practicas/por-recordar` lista a quién habría que avisar, pero el envío queda fuera de alcance |
| **Búsqueda por texto en el catálogo** | Sin cambios. `GET /api/servicios` solo filtra por `tipo`, `carrera_id`, `estudiante_id` y `activo` |
| **Videollamada integrada** | Sin cambios. `turno.link_videollamada` existe como columna; se sigue llenando a mano |
| ~~Vinculación real de LinkedIn~~ | **Ya no aplica**: el componente `LinkedInButton` que era un stub ya no existe en el código (no quedó rastro en `frontend/`); probablemente cayó en la limpieza del rediseño |
| **Multi-timezone** | Sin cambios. Post-MVP, documentado en `README_TURNOS.md` |
| **App móvil** | Sin cambios. No iniciada |
| **CI/CD** | ⚠ **cambió**: ahora hay CI real para el backend (`backend-tests.yml`, corre los 54 tests contra un Postgres efímero en cada push/PR a `main` que toque `backend/` o `tests/`). Sigue sin CI para el frontend: ni lint/build ni la suite de Playwright corren en ningún pipeline |
| **Colas de trabajo del Banco de Turnos** | En desarrollo fuera de `main`. |

---

## 13 — Decisiones arquitectónicas clave

### 13.1 TPT en vez de TPH para Servicio y Trabajo

**Decisión:** `UseTptMappingStrategy()` — una tabla por tipo concreto, con la PK de la hija actuando también como FK a la padre.

**Por qué:** con TPH (una sola tabla + discriminador), todas las columnas específicas de cada vertical deberían ser nullable en la misma tabla. `trabajo` tendría `supervisor_matricula_snapshot` nullable conviviendo con `plazo_entrega_fecha` nullable y `materia_snapshot` nullable — y **nada a nivel de schema impediría** un trabajo de Clase con matrícula de supervisor. TPT permite que cada tabla declare sus columnas `NOT NULL` donde corresponde. En un dominio con evidencia legal (Salud), que la base rechace estados imposibles vale el JOIN extra.

**Costo aceptado:** cada consulta al DbSet base hace JOIN con las hijas. En este volumen es irrelevante.

### 13.2 Catálogo cerrado en PC/Salud, libre en Clase

**Por qué:** el catálogo cerrado es el mecanismo que hace cumplible la promesa "estudiante verificado ofreciendo lo que su carrera lo habilita a ofrecer". En Salud es directamente una cuestión de incumbencias profesionales. En Clase, en cambio, "doy apoyo de análisis matemático" no requiere que una facultad apruebe la redacción — imponer catálogo ahí sería fricción sin beneficio, y además es la vertical de mayor volumen esperado.

### 13.3 Snapshots por valor

**Por qué, dos razones distintas:**
1. **Independencia contractual:** el estudiante puede editar precio o dar de baja el servicio sin alterar trabajos en curso.
2. **Evidencia legal (Salud):** la pregunta "¿quién supervisó esta práctica?" debe responderse desde el trabajo, sin depender de que el supervisor siga cargado con esa matrícula.

El Banco de Turnos reutiliza este mismo patrón para su propia evidencia legal: ver §13.16.

### 13.4 State machine unificada de 7 estados

**Por qué:** tres máquinas de estado separadas habrían triplicado la lógica de permisos, historial y efectos sobre el pago. Con una sola, las diferencias por vertical se expresan como **guardas puntuales** (Salud exige consentimiento; Clase/Salud bloquean el completado manual) en vez de como tres implementaciones paralelas.

**Costo aceptado:** `Entregado` quedó sin uso en Clase y Salud — un estado válido en el enum que esas verticales nunca visitan. Documentado, no accidental.

### 13.5 Session pooler (5432), nunca transaction pooler (6543)

**Por qué:** el transaction pooler colgó las migrations con "Timeout during reading attempt". El DDL de EF Core (transacciones largas, prepared statements) no es compatible con el modo transaction del pooler de Supabase. Regla dura en `CLAUDE.md`. Sin cambios.

### 13.6 Feature Folders en vez de Clean Architecture

**Por qué:** pragmatismo. Un cambio de negocio toca un directorio en vez de cinco capas. El costo es que no hay dominio aislado de EF: los services hablan `AppDbContext` directo. Para un equipo chico en refactor acelerado, la navegabilidad gana sobre la testabilidad teórica. **Matiz desde julio:** ahora sí hay tests — de integración, contra un `AppDbContext` real levantado con Testcontainers, no unitarios con el dominio aislado. Es coherente con la decisión: se testea el comportamiento observable, no se fuerza una capa de dominio que el proyecto nunca quiso tener.

### 13.7 Server Components para lo público

**Por qué:** SEO y velocidad. El catálogo y los portafolios son las páginas que Google debe indexar y que un cliente nuevo ve primero; renderizarlas en el servidor entrega HTML con contenido en el primer byte. Todo lo autenticado sigue siendo client-side porque depende de cookies y contexto de React. Sin cambios: siguen siendo Server Components 11 de las 23 páginas actuales, la misma proporción que antes.

### 13.8 Zero-deps salvo date-fns

**Por qué:** consistencia con el estilo artesanal del proyecto y control total del bundle. La excepción de date-fns se justifica en tres necesidades concretas: locale `es`, aritmética de semanas en el selector de slots, y la conversión tz-segura. Reimplementar eso a mano habría sido peor. Sin cambios en las dependencias de **producción** (siguen siendo 4); las nuevas devDependencies (Playwright, axe-core) son herramientas de test, no código que viaja al bundle.

### 13.9 JWT en cookie, no en localStorage

**Por qué (documentado en `session.ts`):** (1) `localStorage` no existe durante el render del servidor, así que rompería cualquier SSR; (2) una cookie permite proteger rutas con middleware más adelante. No es httpOnly porque el cliente necesita leerla para el header `Bearer` — el comentario reconoce que lo ideal en producción sería una cookie httpOnly emitida por el backend. Sin cambios.

### 13.10 Enums nuevos como string en la DB

**Por qué:** legibilidad. `SELECT * FROM trabajo WHERE estado = 'Completado'` se entiende sin consultar el código; `estado = 4` no. Además, insertar un valor nuevo en medio del enum de C# no corrompe datos existentes. Los enums viejos siguen como int por deuda técnica consciente (§12.2 #4). Los enums nuevos del Banco de Turnos (`EstadoPracticaClinica`, `EstadoInscripcionPractica`) siguen esta misma convención: confirmado con `HasConversion<string>()` en `AppDbContext`.

### 13.11 Comisión snapshoteada al contratar

**Por qué:** un contrato no cambia retroactivamente. Si LEX sube el take rate del 10% al 15%, los trabajos ya contratados deben liquidarse al 10%. Por eso `pago.porcentaje_comision_lex` es una columna del pago, no una lectura de configuración al momento de liberar. Sin cambios.

### 13.12 DB en UTC, frontend convierte con offset fijo

**Por qué:** la DB guarda instantes (`timestamptz`), que son inequívocos. La conversión a hora AR usa **offset fijo −3** en vez de `TimeZoneInfo` por dos razones: Argentina no aplica DST desde 2009, y la tzdata no está disponible de forma uniforme en el contenedor Linux del deploy. La regla vive en **un solo archivo** por lado (`HorarioArgentina.cs` / los helpers `addHours(-3)`). El Banco de Turnos reutiliza la misma regla y el mismo archivo en vez de reimplementarla (`README_PRACTICAS.md`).

**Por qué `DateTime` y no `DateTimeOffset`:** `DateTimeOffset` daría la ilusión de soporte multi-timezone sin resolver el problema real, que es guardar la zona horaria **del usuario**, no la del momento en que se creó el registro.

### 13.13 Módulo Solicitudes pausado

**Por qué:** demanda abierta con postulaciones libres **elude** la validación carrera + año mínimo que es el diferencial del producto. Pausarlo (invisible en Swagger + Admin-only) en vez de borrarlo preserva las entidades y las tablas para cuando se decida su forma final. Sin cambios: sigue pausado, mismo blindaje.

### 13.14 El libro de movimientos como fuente de verdad

**Por qué:** un contador de "cuánto se liberó" se desincroniza. Sumar asientos no. Es lo que permite que la última fracción pague el remanente exacto y que el libro cierre contra el monto contratado hasta el centavo. Sin cambios — y es lo mismo que ahora permite que `ReembolsarPagoAsync` calcule el remanente correcto en vez del total (§15.1 original, hoy resuelto).

### 13.15 404 en vez de 403 para recursos ajenos

**Por qué:** distinguirlos filtra información. Un 403 confirma que el pago 47 existe; un 404 no dice nada. Aplicado en Pagos, Turnos, Sesiones y, desde este cambio, también en Prácticas del Banco de Turnos (`README_PRACTICAS.md`: "uno ajeno responde 404, igual que uno inexistente") — ⚠ pero **sigue sin aplicarse** en Trabajos ni Reseñas (§15.4 🔒).

### 13.16 Banco de Turnos como agregado aislado, no una cuarta vertical — **nuevo**

**Decisión:** las prácticas clínicas sin costo viven en `Features/Practicas` y `Features/Materias`, con sus propias tablas (`materia`, `practica_clinica`, `inscripcion_practica`, `constancia_practica`), sin ninguna FK hacia `Pago`, `Trabajo`, `Turno` ni `Sesion`, y sin que sus services inyecten `IPagoService`/`ITrabajoService`/`ITurnoService`/`ISesionService`.

**Por qué:** el marketplace va en una dirección (el estudiante cobra); el Banco de Turnos va en la contraria y sin dinero. Reusar la máquina de estados de `Trabajo` habría heredado sus transiciones de disputa y reembolso, que tienen problemas conocidos (§15.1). El eje habilitante también es distinto: una `Materia` de una carrera verificada, no una entrada del catálogo de servicios — aunque sí reutiliza `ServicioPublicacionValidator.ValidarEstudianteAsync` tal cual, porque esa parte (rol Estudiante activo + carrera verificada) es idéntica.

### 13.17 Concurrencia optimista con la columna de sistema `xmin` de Postgres — **nuevo**

**Decisión:** `Pago` y `Trabajo` declaran `xmin` como `IsConcurrencyToken()` (migración `ConcurrenciaOptimistaXmin`). `AppDbContext.SaveChangesAsync` atrapa `DbUpdateConcurrencyException` y la traduce a una `ConflictException` → **409**, centralizado en un solo lugar para que cubra cualquier service que escriba sobre esas dos entidades.

**Por qué:** dos escrituras concurrentes sobre el mismo `Pago` o `Trabajo` (ej. dos requests liberando el mismo escrow) antes se pisaban en silencio. `xmin` es una columna de sistema que ya existe en toda tabla de Postgres: no requiere agregar una columna `RowVersion` propia. El comentario en el código deja constancia de un intento descartado: pedirle a EF Core un `RowVersion` común (`uint RowVersion` "a secas") genera un `AddColumn("xmin", ...)` real, que Postgres rechaza por ser un nombre de columna de sistema reservado — de ahí la necesidad de mapearla explícitamente.

**Costo aceptado:** solo cubre `Pago` y `Trabajo`, no las demás entidades de escritura concurrente (ej. `Turno`, `InscripcionPractica`, que se protegen con otros mecanismos: validación de intervalos en transacción, índice único parcial).

### 13.18 Verificación institucional: comprobante opcional al activar, obligatorio (o con observaciones) al aprobar — **nuevo**

**Decisión:** `POST /api/perfil/activar-estudiante` acepta un link (`documentoComprobante`, solo `http`/`https`) pero no lo exige. `POST /api/admin/verificaciones/{estudianteId}/{carreraId}/aprobar` sí lo exige, salvo que el Admin deje `observaciones` explicando cómo verificó de otra forma (ej. constancia en papel, en persona).

**Por qué:** un estudiante tiene que poder registrarse y explorar sin trámite previo, para eso existe el estado `Pendiente`. Pero aprobar sin evidencia ni registro de cómo se constató convertiría la verificación institucional —el diferencial del producto— en un sello de goma. La asimetría (opcional al pedir, obligatorio o auditado al conceder) empuja la carga de la prueba al momento correcto.

### 13.19 Códigos de constancia criptográficos, nunca derivados del Id — **nuevo**

**Por qué:** `GET /api/constancias/{codigo}` es público. Si el código fuera secuencial o derivado del Id (`LEX-000042`), cualquiera podría enumerar constancias ajenas y, con ellas, nombres de estudiantes y materias. `CodigoConstancia.Generar()` usa `RandomNumberGenerator` (criptográfico, no `Random`) sobre el alfabeto Crockford base32 (excluye `I L O U`, 40 bits), elegido para poder dictarse y copiarse a mano sin ambigüedad — la misma razón por la que `Normalizar()` corrige `O→0` e `I/L→1` al buscar.

---

## 14 — Métricas del proyecto

**Metodología:** todos los conteos de esta sección se recalcularon con comandos reales sobre el worktree de solo lectura (commit `38d578e`, rama `main`, 111 commits), el mismo día que el resto de esta actualización. Donde el criterio no es obvio, lo anoto en una nota al pie de la tabla.

### 14.1 Volumen de código

| Métrica | Valor | Nota |
|---|---|---|
| **Commits en `main`** | **111** | antes 30 |
| **Archivos `.cs`** backend (sin migrations/obj/bin) | **155** | antes 131. `find backend -name "*.cs" \| grep -v -i migrations \| grep -v /obj/ \| grep -v /bin/` |
| **LOC backend** (ídem) | **11.876** | antes 9.553 |
| **Archivos `.ts`/`.tsx`** frontend (sin node_modules/.next) | **146** | antes 72. De estos, 139 son código de producción y 7 son specs/config de Playwright bajo `e2e/` |
| **LOC frontend de producción** (`app/`+`components/`+`lib/`+`contexts/`) | **16.837** | antes 8.720. Se separa de los tests a propósito, igual que el backend separa `tests/` |
| **LOC frontend e2e** (Playwright: specs + `mock-server.mjs` + scripts, incluye `.mjs`) | **713** | no existía en la auditoría original |
| **LOC total (código de producción, backend + frontend)** | **~28.713** | antes ~18.273, mismo criterio (no incluye ningún proyecto de test) |
| **LOC en `tests/Lex.Api.Tests`** | **2.505** en 15 archivos `.cs` | no existía en la auditoría original |
| **LOC en documentación** (README + `CLAUDE.md` + `SMOKE_PRACTICAS.md`) | **1.113** | antes 732 |

### 14.2 Backend

| Métrica | Valor | Nota |
|---|---|---|
| Entidades de dominio | **38** | antes 34. +4: `Materia`, `PracticaClinica`, `InscripcionPractica`, `ConstanciaPractica` |
| Tablas en la DB | **38** | asumiendo la misma correspondencia 1:1 entidad↔tabla que documentó la auditoría original (TPT incluido); no se inspeccionó el schema real de Postgres para esta actualización |
| Enums de dominio (`Domain/Enums/Enums.cs`) | **18** | antes 15 (criterio de la auditoría original). Los 18 actuales son: `TipoCliente`, `EstadoVerificacion`, `EstadoSolicitud`, `EstadoPostulacion`, `EstadoTrabajo`, `TipoPaciente`, `EstadoPago`, `TipoMovimientoPago`, `TipoServicio`, `FormatoEntrega`, `NivelClase`, `ModalidadClase`, `ModalidadSalud`, `DiaSemana`, `EstadoTurno` (los 15 de julio) + `EstadoPracticaClinica`, `EstadoInscripcionPractica` (del Banco de Turnos, nuevos sin ambigüedad) + `EstadoSesion` (no se pudo confirmar si ya existía en julio y la auditoría original lo omitió del conteo, o si es nuevo). Hay además **3 enums fuera de ese archivo** (`FavorDisputa` en `AdminDtos.cs`, `TipoRegistro` en `AuthDtos.cs`, `ParteTrabajo` en `TrabajoService.cs`) que ni esta auditoría ni la original cuentan en la cifra de "enums", por vivir a nivel de DTO/service y no de dominio |
| Controllers | **27** | antes 22. +5: `Admin/VerificacionController`, `Materias/MateriaController`, `Practicas/PracticaController`, `Practicas/InscripcionController`, `Practicas/ConstanciaController` |
| Services (con interfaz, registrados en DI) | **25** | antes 20. Contado por líneas `builder.Services.Add{Scoped,Transient,Singleton}` en `Program.cs`. +4 nuevos de negocio (`IVerificacionService`, `IMateriaService`, `IPracticaService`, `IInscripcionService`); `AdminController` y `EstudianteController` siguen sin service propio, componen otros servicios existentes |
| **Endpoints totales** | **96** | antes 74. Contado por atributos `[Http{Get,Post,Put,Delete,Patch}]` en `Features/**/*.cs` |
| Endpoints pausados | **9** | Solicitudes 5 + Postulaciones 4, sin cambios |
| Endpoints que responden 501 deliberadamente | **1** | `turnos/{id}/confirmar`, sin cambios |
| Endpoints operativos | **~86** | 96 − 9 − 1 |
| Migraciones | **9** | antes 5 |
| Archivo más grande | `DemoService.cs` (**914** líneas) | antes 888 |

**Endpoints por área:**

| Área | # | Nota |
|---|---|---|
| Trabajos (Shared 10 + PC 2 + Clase 2 + Salud 3) | 17 | sin cambios |
| Servicios (Shared 2 + 4×3 verticales) | 14 | sin cambios |
| **Practicas** (Banco de Turnos: `PracticaController` 9 + `InscripcionController` 2 + `ConstanciaController` 1) | **12** | **nuevo** |
| Turnos | 5 | uno responde 501 |
| Disponibilidad | 5 | |
| Solicitudes | 5 | ⏸ pausado |
| **Materias** (Banco de Turnos) | **6** | **nuevo** |
| Catalogo | 4 | todos públicos |
| Postulaciones | 4 | ⏸ pausado |
| **Admin** (`AdminController` 2: ingresos + resolver-disputa; `VerificacionController` 3) | **5** | antes 1. **+4** |
| Pagos | 3 | |
| Sesiones | 3 | |
| Pacientes | 3 | sin PUT/DELETE |
| Resenas | 3 | |
| Auth | 2 | |
| Perfil | 2 | |
| Demo | 2 | |
| Estudiantes | 1 | |

### 14.3 Frontend

| Métrica | Valor | Nota |
|---|---|---|
| Páginas (App Router, `page.tsx`) | **23** | antes 13 |
| Server Components (páginas) | **11** | antes 7. Clasificado por la ausencia de `"use client"` en el propio `page.tsx` (varios delegan a un componente cliente hijo, patrón habitual de Next con `metadata` server-side) |
| Client Components (páginas) | **12** | antes 10 |
| Componentes en `components/` | **70** | antes 35. Incluye los 11 de `components/ds/`, el sistema de diseño nuevo del rediseño (`Dialogo`, `Hoja`, `Chip`, `Toast`, `Credencial`, etc.) |
| Archivos en `lib/` | **24** | antes 15 |
| Contextos | **2** | antes 1. `AuthContext` + `MenuContext` (estado del cajón de navegación) |
| Dependencias de producción | **4** | sin cambios: `next`, `react`, `react-dom`, `date-fns` |
| Dependencias de desarrollo nuevas relevantes | `@playwright/test`, `axe-core` | soportan el e2e y el chequeo de accesibilidad; no viajan al bundle |
| Archivos especiales | `error.tsx`, `loading.tsx`, `not-found.tsx` (+ `loading.tsx` propio de `servicios/[id]`) | sin cambios de fondo |
| Componente más grande | `components/panel/Inicio.tsx` (**502** LOC) | antes `ServicioFormProyectoCerrado` con 344; ese mismo componente hoy mide 311 LOC (se redujo con el rediseño) |
| `TODO`/`FIXME`/`console.log` | **0** | sin cambios |

### 14.4 Cobertura de tests — cambió por completo desde julio

| Métrica | Valor |
|---|---|
| Proyectos de test backend | **1** (`tests/Lex.Api.Tests`, fuera de `backend/`) |
| Tests backend (`[Fact]`/`[Theory]`) | **54**, en 13 clases de test, contra un Postgres real efímero (Testcontainers) |
| CI backend | ✅ `.github/workflows/backend-tests.yml` — corre en cada push/PR a `main` que toque `backend/` o `tests/`, con `timeout-minutes: 20` y publica el `.trx` como artifact |
| Tests E2E frontend (Playwright) | **33 casos**: 19 smoke contra un mock server (`mock-server.mjs` + fixtures JSON), 4 smoke contra el backend real, 10 de regresión visual (snapshots PNG por página × tema claro/oscuro × viewport desktop/mobile) |
| CI frontend | ❌ ninguno. Los tests de Playwright se corren a mano (`npm run test:e2e`, `test:e2e:real`, `test:e2e:update`) |
| Tests unitarios de componentes/lib (Jest, Vitest, Testing Library, etc.) | **0** |

En julio esta tabla eran cuatro ceros. Hoy el backend tiene cobertura de integración real con CI, y el frontend tiene una red de seguridad visual + de humo que todavía no está automatizada.

---

## 15 — Hallazgos de la auditoría

### 15.1 🔴 `ParcialmenteLiberado` sigue sin contarse en el panel de ingresos — sigue vigente

`PagoService.ObtenerIngresosLexAsync` (líneas 334-335) sigue clasificando pagos por `Estado == Liberado` y `Estado == Retenido`. `ParcialmenteLiberado` sigue sin caer en ninguno de los dos. La comisión realmente cobrada de paquetes a medio liberar sigue sin aparecer en ningún número del panel; el trabajo sigue contándose en `pagos.Count` (la cifra que el DTO expone como `CantidadTrabajosConPago`), así que su fila sigue mostrando $0. Sigue documentado en `README_PAGOS.md:107`.

**Lo que sí cambió alrededor de este hallazgo:** el resto del manejo de `ParcialmenteLiberado` mejoró. `ReembolsarPagoAsync` ahora calcula el remanente real (vía `RemanenteAsync`) en vez de devolver `MontoTotal`, así que un pago `ParcialmenteLiberado` ya es reembolsable sin sobre-reembolsar (commit `43cf760`) — algo que la auditoría original no llegó a señalar como riesgo pero que está relacionado. El bug que sigue abierto es puntualmente el de **este endpoint de reporte**, no el del negocio del escrow.

### 15.2 ✅ RESUELTO (parcialmente) — La verificación institucional ya tiene implementación

`EstudianteCarrera.EstadoVerificacion` sigue naciendo `Pendiente`, pero desde el commit `aca0ce1` ("verificación de estudiantes por Admin") existe `Features/Admin/VerificacionController` (`GET /api/admin/verificaciones/pendientes`, `POST .../aprobar`, `POST .../rechazar`) con pantalla en `/panel/admin/verificaciones`. Un Admin puede aprobar un vínculo `Pendiente` **o `Rechazado`** (la re-aprobación tras reenviar comprobante es deliberada), y debe dejar `observaciones` si el estudiante no cargó un comprobante (link http/https, opcional al activarse). Se registra quién resolvió y cuándo.

Lo que sigue sin existir es el **workflow formal con convenio institucional** por facultad que describe `README_CATALOGO.md` (reunión, revisión de catálogo, definición de supervisores, firma de acuerdo) — pero eso siempre fue, por diseño, un bloqueante institucional y no técnico. Un estudiante real, hoy, puede terminar verificado por un Admin y publicar; la promesa de producto ya es operable aunque el proceso de verificación en sí sea manual y liviano.

### 15.3 ✅ RESUELTO — `/panel/admin` ya es alcanzable desde la UI

`lib/navegacion.ts` (`seccionesDe`) ahora agrega una sección "Administración" con links a `/panel/admin` (Ingresos) y `/panel/admin/verificaciones` (Verificaciones) cuando `roles.includes("Admin")`. El cableado pendiente que señalaba la auditoría original ya está hecho.

**Nota para no leer esto como una inconsistencia nueva:** `lib/perfil.ts` sigue definiendo `Vista = "Cliente" | "Estudiante" | "Agencia"` sin `"Admin"`, pero eso es correcto y no un vestigio: `Vista` modela a qué rol "te cambiás" en el switcher del panel (algo que tiene sentido para Cliente/Estudiante/Agencia, roles que cambian lo que ves de tu propia cuenta), mientras que Admin es un rol aditivo que agrega una sección más, no una vista que reemplaza a las demás. La navegación lo resuelve correctamente comprobando `roles.includes("Admin")` en paralelo al cambio de `Vista`, no a través de él.

### 15.4 🟠 La convención 404-vs-403 sigue sin ser uniforme — sigue vigente 🔒 revisar antes de publicar

Documentada en `README_PAGOS.md` y `README_TURNOS.md`, y aplicada en Pagos, Turnos, Sesiones y, desde este release, también en Prácticas del Banco de Turnos. Pero:

| Ubicación | Comportamiento con recurso ajeno |
|---|---|
| `PagoService.BuscarParticipandoAsync` | 404 ✅ |
| `TurnoService.ObtenerDetalleAsync` | 404 ✅ |
| `SesionService.ListarDeTrabajoAsync` | 404 ✅ |
| `PracticaService` (inscripción, consulta) | 404 ✅ (nuevo, documentado en `README_PRACTICAS.md`) |
| **`TrabajoService.ObtenerDetalleAsync`** (línea 300) | **403** ⚠ — sin cambios |
| **`TrabajoService.ListarHistorialAsync`** (línea 375) | **403** ⚠ — sin cambios |
| **`ResenaService.ListarPorTrabajoAsync`** (línea 91) | **403** ⚠ — sin cambios |

Un atacante sigue pudiendo enumerar qué IDs de trabajo existen probando `GET /api/trabajos/{id}` y distinguiendo 403 de 404 — exactamente lo que la convención busca evitar. Impacto bajo (solo revela existencia, no datos), pero es una inconsistencia real entre lo documentado y lo implementado, sin cambios desde julio.

### 15.5 🟡 `listarCarreras` sigue duplicada — sigue vigente

Sigue existiendo en `lib/perfil.ts:55` (con normalización tolerante de shape) y en `lib/catalogo.ts:43` (tipada estricta). Ambas pegan a `GET /api/catalogo/carreras`. Sin cambios respecto a julio.

### 15.6 🟡 "Responder reseñas" sigue sin existir — sigue vigente

Sin cambios: no hay endpoint de respuesta ni campo de respuesta en la entidad `Resena`.

### 15.7 ✅ El "404 con status 200 en Server Components" sigue sin reproducirse

`app/servicios/[id]/page.tsx` y `app/estudiantes/[id]/page.tsx` siguen capturando `ApiError` con status 404 y llamando a `notFound()` de `next/navigation`. Sin cambios respecto a julio: sigue sin encontrarse evidencia del bug.

### 15.8 🟡 Inconsistencias entre documentación y código

| # | Documento | Dice | Realidad | Estado |
|---|---|---|---|---|
| 1 | `README_TURNOS.md:236` | Sección **"Liberación fraccionada (Parte 3, pendiente)"** | Parte 3 sigue completa (línea 234 la marca ✅ un poco más arriba) | sigue vigente, sin cambios |
| 2 | `README_ESTADOS_TRABAJO.md` | El texto bajo cada vertical ahora dice "Entregado: sin uso en esta vertical (ver abajo)" | Más abajo, el párrafo explicativo sigue citándose a sí mismo con una frase vieja ("todas las sesiones del paquete fueron realizadas") que **ya no aparece textualmente** en las secciones de arriba | ⚠ **cambió**: la inconsistencia se atenuó (el texto principal ya no es confuso) pero la auto-cita quedó referenciando una frase que ya no existe en el documento — sigue siendo una costura visible de una edición parcial |
| 3 | `Program.cs:132` | Comentario: "aplica migraciones (**crea lex.db si no existe**)" | Vestigio de la era SQLite, sin cambios. Hoy es PostgreSQL | sigue vigente |
| 4 | `diagnostico-prototipo.md` | SQLite, `Controllers/`, 13 controllers, CORS abierto, 3 migraciones, sin Docker | **No pude reverificarlo.** Sigue en `.gitignore`, no está versionado y por lo tanto no existe en este worktree de solo lectura. No puedo confirmar si el archivo real (en la copia de trabajo del usuario) sigue tan desactualizado como en julio, se actualizó, o se borró | ⚠ no verificable desde esta auditoría |
| 5 | `diagnostico-frontend.md` | "Todas las 12 páginas son `use client`", sin archivos especiales | Mismo caso que el anterior: gitignoreado, ausente en este worktree | ⚠ no verificable desde esta auditoría |
| 6 | `lex_schema.sql` | Esquema de referencia | **Confirmado desalineado**: 22 `CREATE TABLE` contra 38 entidades/tablas del modelo actual (faltan, entre otras, todas las tablas TPT de Servicio/Trabajo, `turno`, `sesion`, `disponibilidad_estudiante`, `materia`, `practica_clinica`, `inscripcion_practica`, `constancia_practica`). Sigue sin ser consumido por EF | subió de "🟡 requiere verificación" a **confirmado** |

### 15.9 Endpoints implementados pero no documentados en ningún README — reducido desde julio

Los README ahora cubren bien Catálogo (modelo), Estados (incluida la resolución de disputas), Pagos, Turnos, **y el Banco de Turnos completo** (`README_PRACTICAS.md`: Practicas, Materias, Inscripciones, Constancias, y la bandeja de verificación de Admin). **Estas áreas siguen sin documentación propia:**

| Área | Endpoints | Estado documental |
|---|---|---|
| **Auth** | 2 | Sigue solo mencionada al pasar en `CLAUDE.md`, sin cambios |
| **Perfil** | 2 | La mecánica de comprobante/verificación ya está documentada (en `README_PRACTICAS.md`, no en un README propio de Perfil). La regla "solo clientes Particulares pueden activarse como estudiante" **sigue sin estar en ningún README** — vive solo en `PerfilService.cs` |
| **Resenas** | 3 | Sin documentación, sin cambios |
| **Pacientes** | 3 | Sin documentación, sin cambios. La ausencia de PUT/DELETE sigue sin registrarse como decisión |
| **Estudiantes / portafolio** | 1 | Sin documentación, sin cambios |
| **Demo** | 2 | Sin documentación, sin cambios |
| **Catálogo (endpoints)** | 4 | `README_CATALOGO.md` sigue documentando el **modelo** pero no lista los endpoints |

`README_ESTADOS_TRABAJO.md`, `README_TURNOS.md` y ahora `README_PRACTICAS.md` sí listan sus endpoints en tablas. El área de **Admin** (ingresos, resolver-disputa, verificaciones) ya está documentada entre `README_PAGOS.md`, `README_ESTADOS_TRABAJO.md` y `README_PRACTICAS.md` — es un área que en julio aparecía como pendiente y hoy no lo está.

### 15.10 Observaciones positivas

Para balancear el listado de hallazgos, las mismas tres cosas que la auditoría original encontró —y una cuarta que se sumó en esta actualización:

1. **La densidad de comentarios explicativos se mantiene.** El código nuevo (Banco de Turnos, verificación, concurrencia xmin) sigue el mismo estilo: comenta *por qué*, no *qué*, y casi siempre menciona la alternativa descartada (ej. el comentario sobre por qué `RowVersion` "a secas" no funciona para `xmin`).
2. **La coherencia entre capas de reglas se mantiene y se extiende.** El Banco de Turnos reutiliza `ServicioPublicacionValidator.ValidarEstudianteAsync`, la convención 404 de Pagos/Turnos/Sesiones, y el mismo `HorarioArgentina.cs` para la zona horaria, en vez de reimplementar cada regla.
3. **Cero TODOs, cero `console.log`, cero componentes sobredimensionados.** Ahora en ~28.700 líneas de código de producción (antes ~18.000).
4. **La disciplina de testing nueva es real, no cosmética.** Los 54 tests de backend corren contra Postgres real (no mocks) vía Testcontainers, cubren casos de concurrencia explícitos (`ConcurrenciaTests.cs`, dos escrituras simultáneas) y tienen CI. La suite de Playwright no se limita a humo: incluye regresión visual por tema (claro/oscuro) y viewport, más un chequeo de accesibilidad con `axe-core`. Es la pieza de deuda técnica más citada en la auditoría original (§12.2 #3) y es, con diferencia, la que más avanzó.

---

## Apéndice — Comandos frecuentes

```bash
# Backend
cd backend
dotnet build Lex.sln
dotnet run --project Lex.Api.csproj              # → http://localhost:5156
dotnet ef migrations add <Nombre> --project Lex.Api.csproj
dotnet ef database update --project Lex.Api.csproj
dotnet ef migrations list --project Lex.Api.csproj

# Tests backend (necesita Docker: Testcontainers levanta un postgres:16)
dotnet test tests/Lex.Api.Tests

# Frontend
cd frontend
npm install
npm run dev                                       # → http://localhost:3000
npm run build && npm run start

# Tests E2E frontend (Playwright)
npm run test:e2e                                  # smoke + visual contra mock server
npm run test:e2e:real                              # smoke contra el backend real
npm run test:e2e:update                            # actualiza los snapshots visuales

# Credenciales del seed (Development)
# Las credenciales del seed están en CREDENCIALES_DESARROLLO.md (archivo local, no versionado).
# La contraseña del admin es Lex:AdminPassword en backend/appsettings.json (tampoco se versiona).
```

---

*Documento actualizado el 2026-11-30 contra `main` (commit `38d578e`, 111 commits). Auditoría original de solo lectura: 2026-07-20.*

