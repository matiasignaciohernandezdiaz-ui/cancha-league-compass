// Catálogo de endpoints REST (fuente única del contrato). Cada uno indica:
//   - el permiso que el SERVIDOR debe validar (permissions.ts) y su contexto de propiedad,
//   - la acción del store que hoy cumple esa función en modo demo (para reemplazarla 1 a 1).
// Prefijo común: /api/v1. Todas las respuestas de error usan ProblemDetails (errors.ts).
import type { Action } from "@/features/league/permissions";

export type Module =
  | "Sesión"
  | "Equipos"
  | "Jugadores"
  | "Temporadas"
  | "Torneos"
  | "Partidos"
  | "Clasificación y estadísticas"
  | "Disciplina"
  | "Usuarios"
  | "Notificaciones";

export interface Endpoint {
  module: Module;
  method: "GET" | "POST" | "PUT" | "PATCH" | "DELETE";
  path: string;
  summary: string;
  /** Permiso exigido; "public" = lectura anónima (con filtros de visibilidad); "session" = cualquier usuario autenticado. */
  permission: Action | "public" | "session";
  /** Contexto que el servidor usa para validar propiedad (equipo del delegado, partido asignado...). */
  ownership?: string;
  /** Acción equivalente del store demo (si existe). */
  storeAction?: string;
}

export const API_PREFIX = "/api/v1";

export const ENDPOINTS: Endpoint[] = [
  // Sesión
  {
    module: "Sesión",
    method: "POST",
    path: "/auth/login",
    summary: "Iniciar sesión (devuelve access token; fija refresh token en cookie HttpOnly)",
    permission: "public",
    storeAction: "login",
  },
  {
    module: "Sesión",
    method: "POST",
    path: "/auth/refresh",
    summary: "Renovar el access token con la cookie (rotación y revocación)",
    permission: "public",
  },
  {
    module: "Sesión",
    method: "POST",
    path: "/auth/logout",
    summary: "Cerrar sesión y revocar el refresh token",
    permission: "session",
    storeAction: "logout",
  },
  {
    module: "Sesión",
    method: "GET",
    path: "/auth/me",
    summary: "Usuario de la sesión con sus roles",
    permission: "session",
  },
  {
    module: "Sesión",
    method: "POST",
    path: "/auth/invitations/inspect",
    summary: "Datos de una invitación (token en el cuerpo; correo parcialmente oculto)",
    permission: "public",
  },
  {
    module: "Sesión",
    method: "POST",
    path: "/auth/invitations/accept",
    summary: "Aceptar invitación y definir la contraseña (un solo uso; no inicia sesión)",
    permission: "public",
  },

  // Equipos
  {
    module: "Equipos",
    method: "GET",
    path: "/teams",
    summary: "Listar equipos (filtros: q, status)",
    permission: "public",
  },
  {
    module: "Equipos",
    method: "GET",
    path: "/teams/:teamId",
    summary: "Detalle de equipo",
    permission: "public",
  },
  {
    module: "Equipos",
    method: "GET",
    path: "/teams/:teamId/crest",
    summary: "Escudo (image/webp, ETag; caché pública)",
    permission: "public",
  },
  {
    module: "Equipos",
    method: "POST",
    path: "/teams",
    summary: "Crear equipo",
    permission: "team.create",
    storeAction: "createTeam",
  },
  {
    module: "Equipos",
    method: "PUT",
    path: "/teams/:teamId",
    summary: "Editar equipo",
    permission: "team.edit",
    ownership: "teamId (delegado: su equipo)",
    storeAction: "updateTeam",
  },
  {
    module: "Equipos",
    method: "DELETE",
    path: "/teams/:teamId",
    summary:
      "Eliminar equipo (409 si tiene historial deportivo: se archiva; sin historial, en cascada y delegados sin equipo)",
    permission: "team.delete",
    storeAction: "deleteTeam",
  },

  // Jugadores
  {
    module: "Jugadores",
    method: "GET",
    path: "/players",
    summary: "Listar jugadores (paginado; filtros: q, teamId, position, status)",
    permission: "public",
  },
  {
    module: "Jugadores",
    method: "GET",
    path: "/players/:playerId",
    summary: "Detalle (birthDate solo con personal.view)",
    permission: "public",
  },
  {
    module: "Jugadores",
    method: "GET",
    path: "/players/:playerId/photo",
    summary: "Foto (image/webp, ETag; caché privada)",
    permission: "public",
  },
  {
    module: "Jugadores",
    method: "POST",
    path: "/players",
    summary: "Registrar jugador",
    permission: "player.create",
    ownership: "teamId del cuerpo (delegado: su equipo)",
    storeAction: "savePlayer",
  },
  {
    module: "Jugadores",
    method: "PUT",
    path: "/players/:playerId",
    summary: "Editar o transferir jugador",
    permission: "player.edit",
    ownership: "equipo actual y destino",
    storeAction: "savePlayer",
  },
  {
    module: "Jugadores",
    method: "DELETE",
    path: "/players/:playerId",
    summary: "Eliminar (409 si tiene historial: cambiar estado)",
    permission: "player.delete",
    ownership: "teamId del jugador",
    storeAction: "deletePlayer",
  },

  // Temporadas
  {
    module: "Temporadas",
    method: "GET",
    path: "/seasons",
    summary: "Listar temporadas",
    permission: "public",
  },
  {
    module: "Temporadas",
    method: "POST",
    path: "/seasons",
    summary: "Crear temporada",
    permission: "competition.manage",
    storeAction: "saveSeason",
  },
  {
    module: "Temporadas",
    method: "PUT",
    path: "/seasons/:seasonId",
    summary: "Editar temporada",
    permission: "competition.manage",
    storeAction: "saveSeason",
  },
  {
    module: "Temporadas",
    method: "DELETE",
    path: "/seasons/:seasonId",
    summary: "Eliminar (409 si tiene torneos)",
    permission: "competition.manage",
    storeAction: "deleteSeason",
  },

  // Torneos
  {
    module: "Torneos",
    method: "GET",
    path: "/tournaments",
    summary: "Listar torneos (borradores solo con tournament.viewDraft)",
    permission: "public",
  },
  {
    module: "Torneos",
    method: "GET",
    path: "/tournaments/:tournamentId",
    summary: "Detalle (404 si es borrador y no hay permiso)",
    permission: "public",
  },
  {
    module: "Torneos",
    method: "POST",
    path: "/tournaments",
    summary: "Crear torneo",
    permission: "competition.manage",
    storeAction: "saveTournament",
  },
  {
    module: "Torneos",
    method: "PUT",
    path: "/tournaments/:tournamentId",
    summary: "Editar torneo (formato bloqueado si está activo o tiene partidos)",
    permission: "competition.manage",
    storeAction: "saveTournament",
  },
  {
    module: "Torneos",
    method: "DELETE",
    path: "/tournaments/:tournamentId",
    summary:
      "Eliminar torneo (409 si tiene historial deportivo: se archiva; sin historial, sus partidos programados)",
    permission: "competition.manage",
    storeAction: "deleteTournament",
  },
  {
    module: "Torneos",
    method: "PATCH",
    path: "/tournaments/:tournamentId/status",
    summary: "Cambiar estado (borrador → inscripciones → en curso → finalizado → archivado)",
    permission: "competition.manage",
    storeAction: "setTournamentStatus",
  },
  {
    module: "Torneos",
    method: "POST",
    path: "/tournaments/:tournamentId/teams",
    summary: "Inscribir equipo",
    permission: "competition.manage",
    storeAction: "setInscription",
  },
  {
    module: "Torneos",
    method: "DELETE",
    path: "/tournaments/:tournamentId/teams/:teamId",
    summary: "Retirar equipo (409 si tiene partidos)",
    permission: "competition.manage",
    storeAction: "setInscription",
  },
  {
    module: "Torneos",
    method: "PUT",
    path: "/tournaments/:tournamentId/groups",
    summary: "Asignar grupos (formato grupos)",
    permission: "competition.manage",
    storeAction: "setGroups",
  },
  {
    module: "Torneos",
    method: "POST",
    path: "/tournaments/:tournamentId/schedule",
    summary: "Generar calendario inicial (solo partidos programados, sin resultados)",
    permission: "competition.manage",
    storeAction: "generateTournamentSchedule",
  },
  {
    module: "Torneos",
    method: "POST",
    path: "/tournaments/:tournamentId/next-round",
    summary: "Generar siguiente ronda o cruces",
    permission: "competition.manage",
    storeAction: "generateTournamentNextRound",
  },

  // Partidos
  {
    module: "Partidos",
    method: "GET",
    path: "/matches",
    summary:
      "Listar partidos (paginado; filtros: tournamentId, seasonId, teamId, status, view, from, to)",
    permission: "public",
  },
  {
    module: "Partidos",
    method: "GET",
    path: "/matches/:matchId",
    summary: "Centro del partido (notes solo con notes.view)",
    permission: "public",
  },
  {
    module: "Partidos",
    method: "POST",
    path: "/matches",
    summary: "Programar partido (incluye árbitro)",
    permission: "match.schedule",
    storeAction: "saveMatch",
  },
  {
    module: "Partidos",
    method: "PUT",
    path: "/matches/:matchId",
    summary: "Reprogramar o asignar árbitro",
    permission: "match.schedule",
    storeAction: "saveMatch",
  },
  {
    module: "Partidos",
    method: "DELETE",
    path: "/matches/:matchId",
    summary: "Eliminar partido (409 si tiene historial o ronda siguiente)",
    permission: "match.schedule",
    storeAction: "deleteMatch",
  },
  {
    module: "Partidos",
    method: "PATCH",
    path: "/matches/:matchId/status",
    summary: "Cambiar estado (iniciar, descanso, finalizar, suspender, cancelar)",
    permission: "match.operate",
    ownership: "refereeId (árbitro: asignado)",
    storeAction: "setMatchStatus",
  },
  {
    module: "Partidos",
    method: "PUT",
    path: "/matches/:matchId/squads",
    summary: "Guardar convocatoria de un lado",
    permission: "match.squad",
    ownership: "equipo del lado (delegado) o partido asignado (árbitro)",
    storeAction: "setSquad",
  },
  {
    module: "Partidos",
    method: "GET",
    path: "/matches/:matchId/events",
    summary: "Eventos del partido",
    permission: "public",
  },
  {
    module: "Partidos",
    method: "POST",
    path: "/matches/:matchId/events",
    summary: "Registrar evento (recalcula marcador)",
    permission: "match.operate",
    ownership: "refereeId",
    storeAction: "addEvent",
  },
  {
    module: "Partidos",
    method: "DELETE",
    path: "/matches/:matchId/events/:eventId",
    summary: "Anular evento",
    permission: "match.operate",
    ownership: "refereeId",
    storeAction: "removeEvent",
  },
  {
    module: "Partidos",
    method: "PUT",
    path: "/matches/:matchId/notes",
    summary: "Guardar observaciones",
    permission: "match.operate",
    ownership: "refereeId",
    storeAction: "setMatchNotes",
  },
  {
    module: "Partidos",
    method: "PUT",
    path: "/matches/:matchId/penalties",
    summary: "Registrar penales (eliminatoria empatada)",
    permission: "match.operate",
    ownership: "refereeId",
    storeAction: "setPenalties",
  },

  // Clasificación y estadísticas
  {
    module: "Clasificación y estadísticas",
    method: "GET",
    path: "/tournaments/:tournamentId/standings",
    summary: "Tabla (liga/grupos) o llaves",
    permission: "public",
  },
  {
    module: "Clasificación y estadísticas",
    method: "GET",
    path: "/stats/players",
    summary: "Estadísticas por jugador (filtros: tournamentId, seasonId, teamId)",
    permission: "public",
  },
  {
    module: "Clasificación y estadísticas",
    method: "GET",
    path: "/stats/teams",
    summary: "Rendimiento por equipo",
    permission: "public",
  },
  {
    module: "Clasificación y estadísticas",
    method: "GET",
    path: "/dashboard/summary",
    summary: "Resumen del panel principal",
    permission: "public",
  },

  // Disciplina
  {
    module: "Disciplina",
    method: "GET",
    path: "/sanctions",
    summary:
      "Sanciones automáticas y manuales con avance (paginado; sin borradores; filtros: tournamentId, seasonId, playerId)",
    permission: "public",
  },
  {
    module: "Disciplina",
    method: "POST",
    path: "/sanctions",
    summary: "Registrar sanción manual",
    permission: "discipline.manage",
    storeAction: "saveSanction",
  },
  {
    module: "Disciplina",
    method: "PUT",
    path: "/sanctions/:sanctionId",
    summary: "Editar sanción manual (conserva el equipo; automáticas → 422)",
    permission: "discipline.manage",
    storeAction: "saveSanction",
  },
  {
    module: "Disciplina",
    method: "DELETE",
    path: "/sanctions/:sanctionId",
    summary: "Eliminar sanción manual (automáticas → 422)",
    permission: "discipline.manage",
    storeAction: "deleteSanction",
  },
  {
    module: "Disciplina",
    method: "GET",
    path: "/fines",
    summary: "Multas visibles para el usuario (paginado)",
    permission: "fines.view",
    ownership: "equipo de la multa o equipo actual del jugador (delegado: el suyo)",
  },
  {
    module: "Disciplina",
    method: "POST",
    path: "/fines",
    summary: "Registrar multa",
    permission: "discipline.manage",
    storeAction: "saveFine",
  },
  {
    module: "Disciplina",
    method: "PUT",
    path: "/fines/:fineId",
    summary: "Editar multa (conserva estado; status distinto → 400)",
    permission: "discipline.manage",
    storeAction: "saveFine",
  },
  {
    module: "Disciplina",
    method: "PATCH",
    path: "/fines/:fineId/status",
    summary: "Marcar pagada/pendiente",
    permission: "discipline.manage",
    storeAction: "setFineStatus",
  },
  {
    module: "Disciplina",
    method: "DELETE",
    path: "/fines/:fineId",
    summary: "Eliminar multa",
    permission: "discipline.manage",
    storeAction: "deleteFine",
  },

  // Usuarios y perfil
  {
    module: "Usuarios",
    method: "GET",
    path: "/users",
    summary: "Listar usuarios (paginado; filtros: q, role, active)",
    permission: "users.manage",
  },
  {
    module: "Usuarios",
    method: "POST",
    path: "/users",
    summary: "Crear usuario sin contraseña (la define con una invitación)",
    permission: "users.manage",
    storeAction: "saveUser",
  },
  {
    module: "Usuarios",
    method: "PUT",
    path: "/users/:userId",
    summary: "Editar usuario y roles (≥1 admin activo)",
    permission: "users.manage",
    storeAction: "saveUser",
  },
  {
    module: "Usuarios",
    method: "PATCH",
    path: "/users/:userId/active",
    summary: "Activar/desactivar (nunca eliminar; desactivar revoca sus sesiones)",
    permission: "users.manage",
    storeAction: "setUserActive",
  },
  {
    module: "Usuarios",
    method: "GET",
    path: "/users/referees",
    summary: "Árbitros activos asignables (id y nombre)",
    permission: "match.schedule",
  },
  {
    module: "Usuarios",
    method: "GET",
    path: "/users/:userId/photo",
    summary: "Foto de perfil (image/webp, ETag; caché privada)",
    permission: "session",
  },
  {
    module: "Usuarios",
    method: "POST",
    path: "/users/:userId/invitation",
    summary: "Emitir invitación (enlace con el token en el fragmento; se entrega una sola vez)",
    permission: "users.manage",
  },
  {
    module: "Usuarios",
    method: "DELETE",
    path: "/users/:userId/invitation",
    summary: "Revocar la invitación vigente",
    permission: "users.manage",
  },
  {
    module: "Usuarios",
    method: "PUT",
    path: "/me/profile",
    summary: "Editar perfil propio (nombre, foto, preferencias)",
    permission: "session",
    storeAction: "updateProfile",
  },

  // Notificaciones (derivadas en el servidor; estado de lectura por usuario)
  {
    module: "Notificaciones",
    method: "GET",
    path: "/me/notifications",
    summary: "Notificaciones del usuario según rol, con su estado de lectura",
    permission: "public",
  },
  {
    module: "Notificaciones",
    method: "POST",
    path: "/me/notifications/read",
    summary: "Marcar como leídas (ids)",
    permission: "session",
    storeAction: "markNotificationsRead",
  },
];
