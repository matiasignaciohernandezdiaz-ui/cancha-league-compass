# Contrato de la API — CANCHAPRO AI

Versión 1 · Backend previsto: C# ASP.NET Core Minimal API + EF Core + SQL Server (repositorio separado).
Este documento define cómo hablará el frontend con el backend. **El backend aún no existe**: el frontend
funciona en modo demostración (`VITE_DATA_SOURCE=demo`, datos en `localStorage`).

Fuente única en el código (`src/api/`):

| Archivo | Contenido |
|---|---|
| `contracts.ts` | DTO de solicitudes y respuestas (reutilizan los modelos de `features/league/types.ts`) |
| `endpoints.ts` | Catálogo de endpoints, permiso que valida el servidor y acción equivalente del store demo |
| `authorization.ts` | Matriz de autorización por rol (un test la compara con `permissions.ts`) |
| `errors.ts` | `ProblemDetails`, `ApiError`, mensajes por código HTTP y conversión a errores de formulario |
| `http.ts` | Cliente `fetch` (token en memoria, cookie de refresco, anti-CSRF, reintento tras 401) |
| `query-keys.ts` | Claves de TanStack Query para el modo API |
| `config.ts` / `index.ts` | Selección de la fuente de datos (`demo` \| `api`) |

## Convenciones

- **Base:** `/api/v1`, JSON UTF-8, nombres de campo en camelCase (los mismos de los DTO).
- **Ids:** GUID (`uniqueidentifier`) en minúsculas. Las relaciones viajan solo por id (`teamId`, `seasonId`, `tournamentId`, `matchId`, `playerId`, `refereeId`).
- **Fechas:** `yyyy-mm-dd`; horas `HH:mm`. Zona horaria de la liga: America/Santiago.
- **Opcionales:** se omiten (no se envía `null`).
- **Datos derivados:** marcador, estadísticas, clasificación, campeón y sanciones automáticas los calcula el servidor con las mismas reglas puras del frontend (`match-rules.ts`, `fixtures.ts`, `discipline-rules.ts`, `tournament-rules.ts`). El cliente nunca los envía.
- **Concurrencia:** cada recurso editable devuelve `ETag` (rowversion). Las escrituras envían `If-Match`; si no coincide, `409`.

## Relaciones (SQL Server)

`Seasons 1─N Tournaments` · `Tournaments N─N Teams` (TournamentTeams) · `Teams 1─N Players` ·
`Tournaments 1─N Matches` · `Matches N─N Players` (MatchSquads: lado local/visita) · `Matches 1─N MatchEvents` ·
`Users N─N Roles` (UserRoles) · `Users 1─1 Teams` (delegado, opcional) · `Matches N─1 Users` (árbitro) ·
`Sanctions N─1 Players/Teams/Tournaments` · `Fines N─1 Players o Teams` (exactamente uno) · `AuditLog` (solo backend).

Borrados: equipo y torneo en cascada (como hoy en el store); jugador con historial → `409` (se cambia su estado);
temporada con torneos → `409`; usuarios nunca se eliminan (se desactivan).

## Cambios aprobados (2026-11-28) — pendientes de sincronizar en el frontend

Aprobados por el responsable del proyecto (decisiones D1–D5, E1–E4, F, G, H, I, J y K). El backend ya los aplica. La tabla de endpoints de
más abajo (generada desde `src/api/contract-doc.ts`) y los DTO de `src/api/contracts.ts` ya incluyen sus rutas y tipos; las
pantallas y el store todavía no aplican estas reglas (pendiente de la integración). Ante cualquier diferencia, esta sección prevalece.

| # | Cambio | Detalle | Impacto en el frontend (futuro, en Lovable) |
|---|---|---|---|
| D1 | `DELETE /teams/:teamId` | Si el equipo tiene historial deportivo (partidos iniciados o jugados, eventos, sanciones o multas, propios o de sus jugadores) → `409` con el mensaje "Tiene historial deportivo… cámbiale el estado a inactivo". Sin historial: elimina partidos programados/cancelados con sus convocatorias, inscripciones, jugadores, escudo y desvincula delegados. | `deleteTeam()` del store debe aplicar la misma regla y ofrecer "Archivar (inactivo)" |
| D2 | `PUT /teams/:teamId` | El **delegado no puede cambiar `status`** de su equipo (`403`). Puede reenviar el mismo valor. | Deshabilitar el selector de estado para delegados |
| D5 | `POST/PUT /players` | El **delegado no puede cambiar `status`** de sus jugadores (`403`); al crear solo puede usar `activo`. | Ídem en el formulario de jugador |
| D3 | Imágenes (`crestUrl`, `photoUrl`) | Entrada: *data URL* PNG, JPEG o WebP (máx. 180 KB, 16–4096 px por lado; SVG y otros tipos → `400`). El servidor verifica el contenido real, re-codifica a WebP sin metadatos (lado mayor 512 px) y lo guarda en SQL Server. Respuesta: `crestUrl`/`photoUrl` = `/api/v1/teams/:teamId/crest?v=…` o `/api/v1/players/:playerId/photo?v=…`. Reenviar esa misma URL conserva la imagen; omitir el campo la elimina. Escudos aceptan además URL `https://` externa; fotos de jugador **no** (dato personal). | Compatible con el `FileReader` actual; reducir/comprimir antes de enviar para no superar 180 KB |
| D3 | `GET /api/v1/teams/:teamId/crest` | Nuevo. Público. `image/webp`, `ETag`, `Cache-Control: public, max-age=86400`. `404` si no hay escudo. | Ninguno (se usa la URL recibida) |
| D3 | `GET /api/v1/players/:playerId/photo` | Nuevo. Misma visibilidad que el jugador (público). `image/webp`, `ETag`, `Cache-Control: private, max-age=3600` (no se guarda en cachés compartidas). | Ninguno |
| D4 | Auditoría | Las denegaciones `403` de usuarios autenticados se registran en `AuditLog` (`authz.denied`: usuario, IP, permiso, recurso e id de ruta; sin cuerpos ni datos personales), máx. 1 por usuario+permiso+recurso por minuto y 20 por usuario y minuto. | Ninguno |
| E1 | `DELETE /tournaments/:tournamentId` | Con historial deportivo (partidos iniciados o jugados, eventos o sanciones) → `409` "…finalízalo y archívalo en lugar de eliminarlo". Sin historial: elimina partidos programados/cancelados con sus convocatorias e inscripciones y quita el torneo de las preferencias (`defaultTournamentId`) de los usuarios; no toca equipos ni otros torneos. | `deleteTournament()` del store debe aplicar la regla (hoy borra en cascada) |
| E3 | Torneo `archivado` | Solo lectura: `PUT`, `DELETE`, inscripciones, grupos y calendario → `422` "El torneo está archivado: solo puede volver a finalizado."; `PATCH status` solo a `finalizado`. | Deshabilitar edición en torneos archivados |
| E4 | `POST /tournaments/:id/teams` | Solo equipos con estado `activo`; `inactivo`/`suspendido` → `400` (`errors.teamId`: "Solo se pueden inscribir equipos activos."). | Filtrar equipos no activos en el selector de inscripción |
| E2 | `POST /tournaments/:id/next-round` | Disponible. Cruza a los ganadores de la última ronda en orden de llave, o a los clasificados de grupos (1.º de cada grupo, luego 2.º…; tabla por puntos, diferencia y goles a favor). `200 GenerateResponse`; ronda abierta o campeón definido → `422`. | Ninguno |
| F1 | `DELETE /matches/:matchId` | Con historial (iniciado, jugado o con eventos) → `409`. Sin historial solo se eliminan programados, cancelados o suspendidos; si existe la ronda eliminatoria siguiente → `409`. | `deleteMatch()` del store debe aplicar la regla (hoy borra los eventos) |
| F3 | Partidos de torneos `finalizado`/`archivado` | Toda escritura (programar, reprogramar, eliminar, estado, convocatoria, eventos, observaciones, penales) → `422`. | Deshabilitar acciones en esos torneos |
| F6 | Partidos de torneos `borrador` | `404` en lista, detalle, eventos y operaciones sin `tournament.viewDraft`. | Ninguno |
| — | `POST /matches/:id/events` | `assistPlayerId` solo en `gol` y `playerInId` solo en `sustitucion`; enviarlos en otro tipo → `400` (el servidor no los descarta). `201 MatchEventDto`. Los eventos se listan por minuto y orden de registro. | El store ya los limpia antes de enviar |
| — | Partidos: códigos | Reglas de estado, convocatoria, eventos y penales → `422`; validación de campos → `400`; operaciones simultáneas sobre el mismo partido → `409`. `homeGoals`/`awayGoals` siempre derivados de eventos; `notes` solo con `notes.view`. | Mostrar `title` del ProblemDetails |
| — | Torneos: códigos | `409` = duplicado/integridad/versión (ya inscrito, retiro con partidos, calendario ya generado, historial, `If-Match`); `422` = regla de negocio (transición, requisitos de formato, partidos pendientes, inscripciones cerradas, grupos inválidos, calendario fuera de fechas). `teamIds` conserva el orden de inscripción y `groups` el orden dentro de cada grupo. `POST …/schedule` → `200` `GenerateResponse { created: MatchDto[] }`. | Mostrar `title` del ProblemDetails |
| G1 | `GET /tournaments/:id/standings` | `{ rows: StandingRowDto[], rounds?: { round, matches: MatchDto[] }[] }`. Liga: `rows` (orden de inscripción como último desempate). Grupos: `rows` con `group` (fase de grupos; último desempate `GroupPosition`) y `rounds` si hay eliminatoria. Eliminación: `rows: []` y `rounds` por ronda y orden de llave. Borrador sin `tournament.viewDraft` → `404`. | Añadir `StandingsDto` a `contracts.ts` y adaptar Clasificación a `{ rows, rounds }` |
| G2 | `GET /stats/teams` | `TeamPerformanceDto[]` = campos de `StandingRowDto` (sin `group`) + `yellow`, `red`, `cleanSheets`, `winRate` (entero 0–100, .5 hacia arriba). Solo equipos con partidos jugados; `teamId` filtra el resultado (los rivales cuentan). | Añadir `TeamPerformanceDto` |
| G3 | `GET /dashboard/summary` | `{ teams, activeTeams, players, activeTournaments, activeTournamentNames, matchesPlayed, goals }`. | Añadir `DashboardSummaryDto` |
| G4–G7 | `GET /stats/players`, `/stats/teams`, `/dashboard/summary` | Solo partidos finalizados; marcador desde eventos. **Excluyen siempre torneos en borrador**, también con `tournament.viewDraft`. `teamId` en jugadores = equipo actual (historial completo). Jugadores con actividad, por goles y apellido/nombre (es). Sin paginación. GUID inválido → `400`. | Ninguno adicional |
| H1–H2 | `GET /sanctions` | `PagedResult<SanctionDto>`; `SanctionDto` = `SanctionRecord` + `served`, `remaining`, `completed` (calculados por el servidor) y `version` (solo manuales). Automáticas: `id` `auto-roja-{eventId}` / `auto-amarillas-{eventId}`, derivadas de partidos finalizados. Informativas: no bloquean convocatorias (solo `Player.status = suspendido`). Orden: fecha descendente. | Añadir `served/remaining/completed` a `SanctionRecord` o dejar de calcularlos en el cliente |
| H7 | `GET /sanctions` | **Excluye siempre torneos en borrador**, también para staff. | Ninguno |
| H6/H8 | `POST/PUT/DELETE /sanctions` | `SanctionRequest = { playerId, tournamentId, matches, reason, date }`; `teamId`, `kind` e `id` en el cuerpo → `400`. El servidor fija `teamId` (equipo actual; al editar se conserva si el jugador no cambia). Se admiten torneos finalizados o archivados. `PUT`/`DELETE` de una automática → `422`. `PUT` con `If-Match`. Borrado definitivo, auditado. | No enviar `teamId` en la sanción |
| H3 | `GET /fines` | Staff: todas. Delegado: multas de su equipo y de jugadores que **hoy** pertenecen a su equipo. Árbitro/público → `403`; sin sesión → `401`. Orden: fecha descendente. | Ninguno |
| H4 | `PUT /fines/:fineId` | `status` opcional; distinto del guardado → `400` (`errors.status`). El estado solo cambia con `PATCH …/status`. `PUT`/`PATCH` con `If-Match` (versión antigua → `409`). | Enviar el estado actual o omitirlo |
| H5 | Auditoría de disciplina | `sanction.create/update/delete`, `fine.create/update/delete`, `fine.status` (estado anterior → nuevo). Solo ids, montos, partidos y fechas; nunca el motivo. | Ninguno |
| I1 | `POST /users` | Crea la cuenta **sin contraseña**; la persona la define con una invitación (K1). Correo normalizado (minúsculas, único). `teamId` solo se guarda si `roles` incluye `delegado`. Campos fuera de `UserRequest` → `400`. | Ofrecer «Generar invitación» tras crear |
| I2 | `photoUrl` en `UserRequest` y `ProfileRequest` | Reemplazada por K3. | — |
| K1 | `POST /users/:userId/invitation` | `users.manage`. Solo usuarios activos sin contraseña (si no → `422`; sin `Invitations:AcceptUrl` configurada → `422`). Revoca las invitaciones anteriores. `200 InvitationIssued = { userId, expiresAt, link }`; `link` = `<Invitations:AcceptUrl>#token=<token>` (token de 256 bits en el **fragmento**, nunca en la consulta). Se devuelve **solo en esta respuesta**: no hay forma de volver a consultarlo. Vigencia: `Auth:InvitationHours` (72 h por defecto). `DELETE` en la misma ruta revoca la vigente (`204`; sin vigente → `404`). | Mostrar el enlace una vez para copiarlo y compartirlo por un canal seguro |
| K2 | `POST /auth/invitations/inspect` y `POST /auth/invitations/accept` | Públicos, con el límite de autenticación (`429`). `inspect { token }` → `200 InvitationInfo = { name, email }` con el correo parcialmente oculto (`p***@l***.cl`). `accept { token, password }` → `204` (contraseña según la política; si no → `400` en `errors.password` sin consumir la invitación). Un solo uso; **no inicia sesión**. Token inválido, vencido, usado, revocado o de un usuario inactivo o con contraseña → `400` con el mismo mensaje en `errors.token`. | Pantalla en `Invitations:AcceptUrl` que lee `#token` del fragmento y lo envía en el cuerpo; después, ir a ingresar |
| K3 | Foto de usuario | `photoUrl` como en jugadores: *data URL* PNG/JPEG/WebP (≤ 180 KB) ⇒ se normaliza a WebP de 512 px sin metadatos; reenviar la URL recibida la conserva; vacío u omitido la quita; URL externa → `400`. Solo la propia persona la sube (`PUT /me/profile`); en `POST/PUT /users` el administrador solo puede conservarla o quitarla (una *data URL* → `400`). `UserDto.photoUrl` = `/api/v1/users/:userId/photo?v=…`. `GET /api/v1/users/:userId/photo`: solo con sesión (`401` sin ella), `image/webp`, `ETag`, `Cache-Control: private`. | Carga de foto en Perfil; en Usuarios, solo «Quitar foto» |
| I3 | `PUT /users/:userId`, `PATCH …/active` | `If-Match` (`version` en `UserDto`). Dejar la liga sin administrador activo → `422`. Desactivar revoca de inmediato sesiones y access tokens; reactivar no los devuelve. Los cambios de rol rigen en la siguiente petición. | Ninguno |
| I4 | `GET /users/referees` | `[{ id, name }]` (sin correo), solo árbitros activos, por nombre. | Usar `RefereeDto` |
| I5 | `PUT /me/profile` | Solo `name` y `preferences.defaultTournamentId` (torneo existente y visible para el usuario; si no → `400`). Roles, correo, equipo y estado → `400`. | Ninguno |
| J1 | `GET /me/notifications` | `NotificationDto[]` = `AppNotification` + `read`; derivadas en el servidor con la fecha de la liga (America/Santiago), por fecha descendente. Mismas reglas que `notifications.ts` y la misma visibilidad que cada módulo (torneos visibles, `fines.view` con equipo actual, sanciones sin borradores). Sin sesión: solo próximos partidos públicos. `Cache-Control: private, no-store`. | Usar `read` del servidor en lugar de `notificationsRead` local |
| J2 | `POST /me/notifications/read` | `{ ids: string[] }` (1–200, `tipo:entidad`, ≤ 80). Solo se guardan los ids que el usuario recibe en ese momento; los demás se ignoran. Idempotente → `204`. Sin sesión → `401`. | Lectura masiva = enviar todos los ids visibles |
| — | CSRF (aclara «Autenticación y sesión») | `X-CSRF-TOKEN` se exige solo en `POST /auth/refresh` y `POST /auth/logout`, las únicas rutas que usan la cookie de sesión (`HttpOnly`, `SameSite=Strict`, ruta `/api/v1/auth`). Las demás escrituras se autorizan con `Authorization: Bearer` y no dependen de cookies, por lo que no requieren el token; si se envía, se ignora. | El cliente puede seguir enviándolo en todas las escrituras |
| — | `PlayerDto.birthDate` | Se omite si no hay fecha o si el usuario no tiene `personal.view` sobre el equipo del jugador. En la petición, `""` = sin fecha. | Ninguno |

## Errores y validaciones

Formato **ProblemDetails** (RFC 9457), el estándar de ASP.NET Core:

```json
{ "title": "Datos inválidos", "status": 400, "errors": { "name": ["El nombre es obligatorio."] }, "traceId": "…" }
```

| Código | Uso |
|---|---|
| 400 | Validación de campos (`errors` por campo, mismos textos que `validation.ts`) |
| 401 | Sin sesión o token vencido (el cliente intenta `/auth/refresh` una vez) |
| 403 | Sin permiso según la matriz |
| 404 | No existe **o** no es visible para el usuario (p. ej. torneo en borrador para Público) |
| 409 | Conflicto de integridad o de versión (jugador con historial, retiro con partidos, ETag) |
| 422 | Regla de negocio no cumplida (transición de estado inválida, convocatoria < 7, penales) |
| 429 | Límite de solicitudes |

El frontend convierte `errors` al formato de sus formularios con `toFieldErrors` (un mensaje por campo).

## Paginación, filtros y búsqueda

- Listas grandes (`/players`, `/matches`, `/users`, `/fines`, `/sanctions`) devuelven `PagedResult<T>`: `{ items, page, pageSize, total }`.
- Parámetros comunes: `page` (desde 1), `pageSize` (máx. 100), `q` (texto, sin distinguir mayúsculas ni tildes), `sort` (`campo` o `-campo`).
- Filtros por módulo: ver `TeamQuery`, `PlayerQuery`, `TournamentQuery`, `MatchQuery`, `StatsQuery` en `contracts.ts`.
- La búsqueda global usará estos mismos endpoints con `q` (solo campos públicos).

## Autenticación y sesión (futuro)

- `POST /auth/login` devuelve un **access token JWT** de vida corta que el frontend guarda **solo en memoria**.
- El **refresh token** viaja en cookie `HttpOnly; Secure; SameSite=Strict`, con rotación y revocación en cada uso.
- Las escrituras llevan la cabecera **`X-CSRF-TOKEN`**.
- Claims mínimos: `sub` (User.id), `roles`, `teamId` (delegado). El servidor vuelve a leer roles y estado desde la base de datos en operaciones sensibles.
- Usuario desactivado → sus tokens se revocan y actúa como Público.
- Contraseñas: solo backend, con hash fuerte (ASP.NET Core Identity / PBKDF2 o Argon2). Nunca en el frontend ni en el repositorio.

## Permisos

Los permisos del frontend (`useCan`, store) son **solo de interfaz**. El servidor debe validar **cada** endpoint con la
matriz siguiente, incluida la propiedad (equipo del delegado, partido asignado al árbitro), y filtrar lo que devuelve:
Público no recibe `birthDate`, multas, observaciones ni torneos en borrador.

<!-- GENERADO:INICIO (no editar a mano: src/api/contract-doc.ts) -->

## Endpoints

### Sesión

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| POST | `/api/v1/auth/login` | Iniciar sesión (devuelve access token; fija refresh token en cookie HttpOnly) | `public` | — |
| POST | `/api/v1/auth/refresh` | Renovar el access token con la cookie (rotación y revocación) | `public` | — |
| POST | `/api/v1/auth/logout` | Cerrar sesión y revocar el refresh token | `session` | — |
| GET | `/api/v1/auth/me` | Usuario de la sesión con sus roles | `session` | — |
| POST | `/api/v1/auth/invitations/inspect` | Datos de una invitación (token en el cuerpo; correo parcialmente oculto) | `public` | — |
| POST | `/api/v1/auth/invitations/accept` | Aceptar invitación y definir la contraseña (un solo uso; no inicia sesión) | `public` | — |

### Equipos

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/teams` | Listar equipos (filtros: q, status) | `public` | — |
| GET | `/api/v1/teams/:teamId` | Detalle de equipo | `public` | — |
| GET | `/api/v1/teams/:teamId/crest` | Escudo (image/webp, ETag; caché pública) | `public` | — |
| POST | `/api/v1/teams` | Crear equipo | `team.create` | — |
| PUT | `/api/v1/teams/:teamId` | Editar equipo | `team.edit` | teamId (delegado: su equipo) |
| DELETE | `/api/v1/teams/:teamId` | Eliminar equipo (409 si tiene historial deportivo: se archiva; sin historial, en cascada y delegados sin equipo) | `team.delete` | — |

### Jugadores

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/players` | Listar jugadores (paginado; filtros: q, teamId, position, status) | `public` | — |
| GET | `/api/v1/players/:playerId` | Detalle (birthDate solo con personal.view) | `public` | — |
| GET | `/api/v1/players/:playerId/photo` | Foto (image/webp, ETag; caché privada) | `public` | — |
| POST | `/api/v1/players` | Registrar jugador | `player.create` | teamId del cuerpo (delegado: su equipo) |
| PUT | `/api/v1/players/:playerId` | Editar o transferir jugador | `player.edit` | equipo actual y destino |
| DELETE | `/api/v1/players/:playerId` | Eliminar (409 si tiene historial: cambiar estado) | `player.delete` | teamId del jugador |

### Temporadas

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/seasons` | Listar temporadas | `public` | — |
| POST | `/api/v1/seasons` | Crear temporada | `competition.manage` | — |
| PUT | `/api/v1/seasons/:seasonId` | Editar temporada | `competition.manage` | — |
| DELETE | `/api/v1/seasons/:seasonId` | Eliminar (409 si tiene torneos) | `competition.manage` | — |

### Torneos

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/tournaments` | Listar torneos (borradores solo con tournament.viewDraft) | `public` | — |
| GET | `/api/v1/tournaments/:tournamentId` | Detalle (404 si es borrador y no hay permiso) | `public` | — |
| POST | `/api/v1/tournaments` | Crear torneo | `competition.manage` | — |
| PUT | `/api/v1/tournaments/:tournamentId` | Editar torneo (formato bloqueado si está activo o tiene partidos) | `competition.manage` | — |
| DELETE | `/api/v1/tournaments/:tournamentId` | Eliminar torneo (409 si tiene historial deportivo: se archiva; sin historial, sus partidos programados) | `competition.manage` | — |
| PATCH | `/api/v1/tournaments/:tournamentId/status` | Cambiar estado (borrador → inscripciones → en curso → finalizado → archivado) | `competition.manage` | — |
| POST | `/api/v1/tournaments/:tournamentId/teams` | Inscribir equipo | `competition.manage` | — |
| DELETE | `/api/v1/tournaments/:tournamentId/teams/:teamId` | Retirar equipo (409 si tiene partidos) | `competition.manage` | — |
| PUT | `/api/v1/tournaments/:tournamentId/groups` | Asignar grupos (formato grupos) | `competition.manage` | — |
| POST | `/api/v1/tournaments/:tournamentId/schedule` | Generar calendario inicial (solo partidos programados, sin resultados) | `competition.manage` | — |
| POST | `/api/v1/tournaments/:tournamentId/next-round` | Generar siguiente ronda o cruces | `competition.manage` | — |

### Partidos

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/matches` | Listar partidos (paginado; filtros: tournamentId, seasonId, teamId, status, view, from, to) | `public` | — |
| GET | `/api/v1/matches/:matchId` | Centro del partido (notes solo con notes.view) | `public` | — |
| POST | `/api/v1/matches` | Programar partido (incluye árbitro) | `match.schedule` | — |
| PUT | `/api/v1/matches/:matchId` | Reprogramar o asignar árbitro | `match.schedule` | — |
| DELETE | `/api/v1/matches/:matchId` | Eliminar partido (409 si tiene historial o ronda siguiente) | `match.schedule` | — |
| PATCH | `/api/v1/matches/:matchId/status` | Cambiar estado (iniciar, descanso, finalizar, suspender, cancelar) | `match.operate` | refereeId (árbitro: asignado) |
| PUT | `/api/v1/matches/:matchId/squads` | Guardar convocatoria de un lado | `match.squad` | equipo del lado (delegado) o partido asignado (árbitro) |
| GET | `/api/v1/matches/:matchId/events` | Eventos del partido | `public` | — |
| POST | `/api/v1/matches/:matchId/events` | Registrar evento (recalcula marcador) | `match.operate` | refereeId |
| DELETE | `/api/v1/matches/:matchId/events/:eventId` | Anular evento | `match.operate` | refereeId |
| PUT | `/api/v1/matches/:matchId/notes` | Guardar observaciones | `match.operate` | refereeId |
| PUT | `/api/v1/matches/:matchId/penalties` | Registrar penales (eliminatoria empatada) | `match.operate` | refereeId |

### Clasificación y estadísticas

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/tournaments/:tournamentId/standings` | Tabla (liga/grupos) o llaves | `public` | — |
| GET | `/api/v1/stats/players` | Estadísticas por jugador (filtros: tournamentId, seasonId, teamId) | `public` | — |
| GET | `/api/v1/stats/teams` | Rendimiento por equipo | `public` | — |
| GET | `/api/v1/dashboard/summary` | Resumen del panel principal | `public` | — |

### Disciplina

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/sanctions` | Sanciones automáticas y manuales con avance (paginado; sin borradores; filtros: tournamentId, seasonId, playerId) | `public` | — |
| POST | `/api/v1/sanctions` | Registrar sanción manual | `discipline.manage` | — |
| PUT | `/api/v1/sanctions/:sanctionId` | Editar sanción manual (conserva el equipo; automáticas → 422) | `discipline.manage` | — |
| DELETE | `/api/v1/sanctions/:sanctionId` | Eliminar sanción manual (automáticas → 422) | `discipline.manage` | — |
| GET | `/api/v1/fines` | Multas visibles para el usuario (paginado) | `fines.view` | equipo de la multa o equipo actual del jugador (delegado: el suyo) |
| POST | `/api/v1/fines` | Registrar multa | `discipline.manage` | — |
| PUT | `/api/v1/fines/:fineId` | Editar multa (conserva estado; status distinto → 400) | `discipline.manage` | — |
| PATCH | `/api/v1/fines/:fineId/status` | Marcar pagada/pendiente | `discipline.manage` | — |
| DELETE | `/api/v1/fines/:fineId` | Eliminar multa | `discipline.manage` | — |

### Usuarios

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/users` | Listar usuarios (paginado; filtros: q, role, active) | `users.manage` | — |
| POST | `/api/v1/users` | Crear usuario sin contraseña (la define con una invitación) | `users.manage` | — |
| PUT | `/api/v1/users/:userId` | Editar usuario y roles (≥1 admin activo) | `users.manage` | — |
| PATCH | `/api/v1/users/:userId/active` | Activar/desactivar (nunca eliminar; desactivar revoca sus sesiones) | `users.manage` | — |
| GET | `/api/v1/users/referees` | Árbitros activos asignables (id y nombre) | `match.schedule` | — |
| GET | `/api/v1/users/:userId/photo` | Foto de perfil (image/webp, ETag; caché privada) | `session` | — |
| POST | `/api/v1/users/:userId/invitation` | Emitir invitación (enlace con el token en el fragmento; se entrega una sola vez) | `users.manage` | — |
| DELETE | `/api/v1/users/:userId/invitation` | Revocar la invitación vigente | `users.manage` | — |
| PUT | `/api/v1/me/profile` | Editar perfil propio (nombre, foto, preferencias) | `session` | — |

### Notificaciones

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/me/notifications` | Notificaciones del usuario según rol, con su estado de lectura | `public` | — |
| POST | `/api/v1/me/notifications/read` | Marcar como leídas (ids) | `session` | — |

## Matriz de autorización

| Acción | Administrador | Organizador | Delegado | Árbitro/Planillero | Público |
|---|---|---|---|---|---|
| Crear equipo (`team.create`) | Sí | Sí | — | — | — |
| Editar equipo (`team.edit`) | Sí | Sí | Su equipo | — | — |
| Eliminar equipo (`team.delete`) | Sí | Sí | — | — | — |
| Registrar jugador (`player.create`) | Sí | Sí | Su equipo | — | — |
| Editar o transferir jugador (`player.edit`) | Sí | Sí | Su equipo | — | — |
| Eliminar jugador (`player.delete`) | Sí | Sí | Su equipo | — | — |
| Temporadas, torneos, inscripciones, grupos y calendarios (`competition.manage`) | Sí | Sí | — | — | — |
| Programar, reprogramar, eliminar partidos y asignar árbitro (`match.schedule`) | Sí | Sí | — | — | — |
| Convocatorias (`match.squad`) | Sí | Sí | Su equipo | Asignado | — |
| Estados, eventos, penales y observaciones del partido (`match.operate`) | Sí | Sí | — | Asignado | — |
| Gestionar sanciones manuales y multas (`discipline.manage`) | Sí | Sí | — | — | — |
| Ver multas (`fines.view`) | Sí | Sí | Su equipo | — | — |
| Ver fecha de nacimiento y edad (`personal.view`) | Sí | Sí | Su equipo | — | — |
| Ver observaciones de partidos (`notes.view`) | Sí | Sí | Sí | Sí | — |
| Ver torneos en borrador (`tournament.viewDraft`) | Sí | Sí | — | — | — |
| Gestionar usuarios y roles (`users.manage`) | Sí | — | — | — | — |
| Restablecer datos de demostración (solo demo) (`demo.reset`) | Sí | — | — | — | — |

<!-- GENERADO:FIN -->
