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

// ---------- Comunes ----------
/** Respuesta paginada (listas grandes: jugadores, partidos, eventos, usuarios, multas). */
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

// ---------- Sesión (futuro JWT) ----------
export interface LoginRequest {
  email: string;
  password: string; // solo viaja por HTTPS al backend; el frontend nunca la guarda
}
export interface SessionResponse {
  accessToken: string; // JWT de vida corta, solo en memoria
  expiresIn: number; // segundos
  user: UserDto;
}

// ---------- Equipos ----------
export type TeamDto = TeamRecord; // `short` lo calcula el servidor
export type TeamRequest = TeamInput;
export interface TeamQuery extends PageQuery {
  status?: TeamRecord["status"];
}

// ---------- Jugadores ----------
/** Público/árbitro: el servidor omite `birthDate` si no tiene `personal.view` sobre el equipo. */
export type PlayerDto = Omit<Player, "birthDate"> & { birthDate?: string };
export type PlayerRequest = Omit<Player, "id">;
export interface PlayerQuery extends PageQuery {
  teamId?: string;
  position?: Player["position"];
  status?: Player["status"];
}

// ---------- Temporadas y torneos ----------
export type SeasonDto = Season;
export type SeasonRequest = Omit<Season, "id">;
export type TournamentDto = Tournament;
/** Inscripciones, estado y grupos se cambian con sus propios endpoints. */
export type TournamentRequest = Omit<Tournament, "id" | "teamIds" | "status" | "groups">;
export interface TournamentQuery extends PageQuery {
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
export type MatchDto = Omit<Match, "notes"> & { notes?: string };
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

// ---------- Disciplina ----------
export type SanctionDto = SanctionRecord; // incluye automáticas (calculadas) y manuales
export type SanctionRequest = Omit<Sanction, "id" | "teamId">; // el servidor fija teamId al crear
export type FineDto = Fine;
export type FineRequest = Omit<Fine, "id">;
export type FineStatusRequest = StatusChangeRequest<FineStatus>;

// ---------- Usuarios y perfil ----------
export type UserDto = User & { roles: Role[] };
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
