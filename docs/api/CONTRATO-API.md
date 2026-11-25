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

### Equipos

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/teams` | Listar equipos (filtros: q, status) | `public` | — |
| GET | `/api/v1/teams/:teamId` | Detalle de equipo | `public` | — |
| POST | `/api/v1/teams` | Crear equipo | `team.create` | — |
| PUT | `/api/v1/teams/:teamId` | Editar equipo | `team.edit` | teamId (delegado: su equipo) |
| DELETE | `/api/v1/teams/:teamId` | Eliminar equipo (cascada: jugadores, partidos, eventos, disciplina; delegados quedan sin equipo) | `team.delete` | — |

### Jugadores

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/players` | Listar jugadores (paginado; filtros: q, teamId, position, status) | `public` | — |
| GET | `/api/v1/players/:playerId` | Detalle (birthDate solo con personal.view) | `public` | — |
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
| DELETE | `/api/v1/tournaments/:tournamentId` | Eliminar torneo y sus partidos/eventos/disciplina | `competition.manage` | — |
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
| DELETE | `/api/v1/matches/:matchId` | Eliminar partido | `match.schedule` | — |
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
| GET | `/api/v1/sanctions` | Sanciones automáticas y manuales con avance (filtros: tournamentId, seasonId, playerId) | `public` | — |
| POST | `/api/v1/sanctions` | Registrar sanción manual | `discipline.manage` | — |
| PUT | `/api/v1/sanctions/:sanctionId` | Editar sanción manual (conserva el equipo) | `discipline.manage` | — |
| DELETE | `/api/v1/sanctions/:sanctionId` | Eliminar sanción manual | `discipline.manage` | — |
| GET | `/api/v1/fines` | Multas visibles para el usuario (paginado) | `fines.view` | equipo de la multa (delegado: el suyo) |
| POST | `/api/v1/fines` | Registrar multa | `discipline.manage` | — |
| PUT | `/api/v1/fines/:fineId` | Editar multa (conserva estado) | `discipline.manage` | — |
| PATCH | `/api/v1/fines/:fineId/status` | Marcar pagada/pendiente | `discipline.manage` | — |
| DELETE | `/api/v1/fines/:fineId` | Eliminar multa | `discipline.manage` | — |

### Usuarios

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/users` | Listar usuarios (paginado; filtros: q, role, active) | `users.manage` | — |
| POST | `/api/v1/users` | Crear usuario (invitación; la contraseña la define el usuario) | `users.manage` | — |
| PUT | `/api/v1/users/:userId` | Editar usuario y roles (≥1 admin activo) | `users.manage` | — |
| PATCH | `/api/v1/users/:userId/active` | Activar/desactivar (nunca eliminar) | `users.manage` | — |
| GET | `/api/v1/users/referees` | Árbitros activos asignables | `match.schedule` | — |
| PUT | `/api/v1/me/profile` | Editar perfil propio (nombre, foto, preferencias) | `session` | — |

### Notificaciones

| Método | Ruta | Descripción | Permiso | Propiedad |
|---|---|---|---|---|
| GET | `/api/v1/me/notifications` | Notificaciones del usuario según rol | `public` | — |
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
