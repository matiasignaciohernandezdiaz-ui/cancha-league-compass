// DTO de la API. Reutilizan los modelos del dominio (types.ts) para no duplicar definiciones:
// el JSON de la API usa exactamente estos nombres en camelCase, ids GUID y fechas ISO.
//   - Fechas: "yyyy-mm-dd" (date en SQL Server); horas: "HH:mm" (time).
//   - Ids: GUID en minúsculas (uniqueidentifier). Las relaciones viajan solo por id.
//   - Campos opcionales: se omiten (no se envía null).
//   - Datos derivados (marcador, estadísticas, clasificación, sanciones automáticas) los calcula el
//     servidor con las mismas reglas puras del frontend; el cliente nunca los envía.
import type {
  Fine,
  FineStatus,
  Match,
  MatchEvent,
  MatchStatus,
  Player,
  Role,
  Sanction,
  Season,
  TeamInput,
  TeamRecord,
  Tournament,
  TournamentStatus,
  User,
  UserPreferences,
} from "@/features/league/types";
import type { EventInput } from "@/features/league/match-rules";
import type { SanctionRecord } from "@/features/league/discipline-rules";
import type { NotificationKind } from "@/features/league/notifications";

// ---------- Comunes ----------
/** Respuesta paginada (jugadores, partidos, usuarios, multas y sanciones). */
export interface PagedResult<T> {
  items: T[];
  page: number; // 1-based
  pageSize: number; // máx. 100
  total: number;
}
export interface PageQuery {
  page?: number;
  pageSize?: number;
  /** Texto libre (búsqueda insensible a mayúsculas y tildes). */
  q?: string;
  /** Orden: "campo" o "-campo" (descendente). */
  sort?: string;
}
/** Concurrencia optimista: el servidor devuelve ETag/rowversion; el cliente lo envía en If-Match. */
export type WithVersion<T> = T & { version?: string };
/** Página y tamaño (máx. 100), sin texto ni orden. */
export type PageOnlyQuery = Pick<PageQuery, "page" | "pageSize">;

// ---------- Sesión ----------
export interface LoginRequest {
  email: string;
  password: string; // solo viaja por HTTPS al backend; el frontend nunca la guarda
}
export interface SessionResponse {
  accessToken: string; // JWT de vida corta, solo en memoria
  expiresIn: number; // segundos
  user: UserDto;
}

// ---------- Invitaciones (K1–K2) ----------
/** Respuesta de POST /users/:userId/invitation. `link` lleva el token en el fragmento (#token=…) y solo se entrega aquí. */
export interface InvitationIssued {
  userId: string;
  expiresAt: string; // fecha y hora ISO 8601 (UTC)
  link: string;
}
export interface InvitationTokenRequest {
  token: string;
}
export interface InvitationAcceptRequest {
  token: string;
  password: string;
}
/** Datos para confirmar la invitación; el correo llega parcialmente oculto ("p***@l***.cl"). */
export interface InvitationInfo {
  name: string;
  email: string;
}

// ---------- Equipos ----------
/** `short` lo calcula el servidor; `crestUrl` = /api/v1/teams/:teamId/crest?v=… o URL https externa. */
export type TeamDto = WithVersion<TeamRecord>;
export type TeamRequest = TeamInput;
/** Lista completa (sin paginación). */
export interface TeamQuery {
  q?: string;
  status?: TeamRecord["status"];
}

// ---------- Jugadores ----------
/** El servidor omite `birthDate` si no hay fecha o falta `personal.view` sobre el equipo; `photoUrl` = /api/v1/players/:playerId/photo?v=…. */
export type PlayerDto = WithVersion<Omit<Player, "birthDate"> & { birthDate?: string }>;
/** `birthDate` "" = sin fecha. */
export type PlayerRequest = Omit<Player, "id">;
/** sort: "name" | "-name" | "number" | "-number". */
export interface PlayerQuery extends PageQuery {
  teamId?: string;
  position?: Player["position"];
  status?: Player["status"];
}

// ---------- Temporadas y torneos ----------
export type SeasonDto = WithVersion<Season>;
export type SeasonRequest = Omit<Season, "id">;
export type TournamentDto = WithVersion<Tournament>;
/** Inscripciones, estado y grupos se cambian con sus propios endpoints. */
export type TournamentRequest = Omit<Tournament, "id" | "teamIds" | "status" | "groups">;
/** Lista completa (sin paginación). */
export interface TournamentQuery {
  q?: string;
  seasonId?: string;
  format?: Tournament["format"];
  status?: TournamentStatus;
}
export interface InscriptionRequest {
  teamId: string;
}
export interface StatusChangeRequest<S> {
  status: S;
}
export interface GroupsRequest {
  groups: string[][];
}
export interface GenerateResponse {
  created: MatchDto[];
}

// ---------- Partidos ----------
/** `homeGoals`/`awayGoals` derivados de los eventos. `notes` solo con `notes.view`. */
export type MatchDto = WithVersion<Omit<Match, "notes"> & { notes?: string }>;
export type MatchRequest = Pick<
  Match,
  | "tournamentId"
  | "stage"
  | "round"
  | "group"
  | "homeId"
  | "awayId"
  | "date"
  | "time"
  | "venue"
  | "refereeId"
>;
/** sort: "date" | "-date". */
export interface MatchQuery extends PageQuery {
  tournamentId?: string;
  seasonId?: string;
  teamId?: string;
  status?: MatchStatus;
  /** "proximos" | "jugados" | "suspendidos" | "todos" (mismas vistas que la interfaz). */
  view?: string;
  from?: string;
  to?: string;
}
export interface SquadRequest {
  side: "home" | "away";
  playerIds: string[];
}
export type MatchEventDto = MatchEvent;
export type MatchEventRequest = EventInput;
export interface NotesRequest {
  notes: string; // máx. 500
}
export interface PenaltiesRequest {
  home: number;
  away: number;
}

// ---------- Clasificación y estadísticas (solo lectura, calculadas en el servidor) ----------
export interface StandingRowDto {
  teamId: string;
  played: number;
  won: number;
  drawn: number;
  lost: number;
  goalsFor: number;
  goalsAgainst: number;
  points: number;
  group?: number;
}
export interface PlayerStatsDto {
  playerId: string;
  matches: number;
  goals: number;
  assists: number;
  yellow: number;
  red: number;
}
export interface StatsQuery {
  tournamentId?: string;
  seasonId?: string;
  teamId?: string;
}
/** Ronda de llaves: partidos en orden de llave (G1). */
export interface BracketRoundDto {
  round: number;
  matches: MatchDto[];
}
/** GET /tournaments/:tournamentId/standings. Liga: `rows`; grupos: `rows` con `group` y `rounds` si hay eliminatoria; eliminación: `rows: []` y `rounds`. */
export interface StandingsDto {
  rows: StandingRowDto[];
  rounds?: BracketRoundDto[];
}
/** GET /stats/teams (G2): fila de la tabla sin `group` + tarjetas, vallas invictas y % de victorias (0–100). */
export interface TeamPerformanceDto extends Omit<StandingRowDto, "group"> {
  yellow: number;
  red: number;
  cleanSheets: number;
  winRate: number;
}
/** GET /dashboard/summary (G3). */
export interface DashboardSummaryDto {
  teams: number;
  activeTeams: number;
  players: number;
  activeTournaments: number;
  activeTournamentNames: string[];
  matchesPlayed: number;
  goals: number;
}

// ---------- Disciplina ----------
/** Automáticas (id "auto-…", sin `version`) y manuales, con avance calculado por el servidor (H2). */
export type SanctionDto = WithVersion<
  SanctionRecord & { teamId: string; served: number; remaining: number; completed: boolean }
>;
export type SanctionRequest = Omit<Sanction, "id" | "teamId">; // el servidor fija teamId al crear
export interface SanctionQuery extends PageOnlyQuery {
  tournamentId?: string;
  seasonId?: string;
  playerId?: string;
}
export type FineDto = WithVersion<Fine>;
/** `status` opcional al crear (pendiente); en PUT debe coincidir con el guardado (se cambia con PATCH, H4). */
export type FineRequest = Omit<Fine, "id" | "status"> & { status?: FineStatus };
export type FineStatusRequest = StatusChangeRequest<FineStatus>;

// ---------- Usuarios y perfil ----------
/** `photoUrl` = /api/v1/users/:userId/photo?v=… (K3). */
export type UserDto = WithVersion<User & { roles: Role[] }>;
export interface UserQuery extends PageOnlyQuery {
  q?: string;
  role?: Role;
  active?: boolean;
}
/** GET /users/referees (I4): solo árbitros activos, sin correo. */
export interface RefereeDto {
  id: string;
  name: string;
}
export interface UserRequest {
  name: string;
  email: string;
  photoUrl?: string;
  active: boolean;
  teamId?: string; // obligatorio si roles incluye "delegado"
  roles: Role[];
}
export interface UserActiveRequest {
  active: boolean;
}
export interface ProfileRequest {
  name: string;
  photoUrl?: string;
  preferences: UserPreferences;
}

// ---------- Notificaciones (J1–J2) ----------
/** Derivada en el servidor; `read` según lo marcado por el usuario (siempre false sin sesión). */
export interface NotificationDto {
  id: string; // "tipo:entidad"
  kind: NotificationKind;
  title: string;
  description: string;
  date: string;
  matchId?: string;
  read: boolean;
}
/** 1–200 ids "tipo:entidad" (≤ 80 caracteres). */
export interface NotificationReadRequest {
  ids: string[];
}
