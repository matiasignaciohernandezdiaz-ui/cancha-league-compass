// Modelos compartidos de la liga. Alineados con los futuros DTO de la API ASP.NET Core / SQL Server.
// Las relaciones se guardan solo por id (teamId, seasonId, tournamentId) para no duplicar datos.
// Todos los id son GUID (uniqueidentifier en SQL Server).

export type TeamStatus = "activo" | "inactivo" | "suspendido";
export interface TeamRecord {
  id: string;
  name: string;
  short: string;
  coach: string;
  description: string;
  color: string; // color CSS (hex u oklch)
  crestUrl?: string | undefined; // imagen del escudo (data URL local; URL de la API en el futuro)
  status: TeamStatus;
  createdAt: string; // ISO yyyy-mm-dd
}
export type TeamInput = Omit<TeamRecord, "id" | "createdAt" | "short">;

export type Position = "POR" | "DEF" | "MED" | "DEL";
export type PlayerStatus = "activo" | "lesionado" | "suspendido";
/** Estadísticas derivadas de convocatorias y eventos (no se guardan). */
export interface PlayerStats {
  matches: number;
  goals: number;
  assists: number;
  yellow: number;
  red: number;
}
export interface Player {
  id: string;
  firstName: string;
  lastName: string;
  teamId: string;
  position: Position;
  number: number;
  birthDate: string; // ISO yyyy-mm-dd, opcional ("")
  nationality: string;
  photoUrl?: string | undefined; // data URL local; URL de la API en el futuro
  status: PlayerStatus;
}

export type SeasonStatus = "planificada" | "en-curso" | "finalizada";
export interface Season {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  status: SeasonStatus;
}

export type TournamentStatus =
  "borrador" | "inscripciones" | "en-curso" | "finalizado" | "archivado";
/** liga: todos contra todos · eliminacion: llaves directas · grupos: fase de grupos + eliminatoria. */
export type TournamentFormat = "liga" | "eliminacion" | "grupos";
export interface Tournament {
  id: string;
  name: string;
  description: string;
  seasonId: string;
  format: TournamentFormat;
  startDate: string;
  endDate: string;
  status: TournamentStatus;
  teamIds: string[]; // inscripciones (futura tabla TournamentTeams)
  /** Solo formato "grupos": cantidad de grupos y clasificados por grupo. */
  groupCount?: number | undefined;
  qualifiersPerGroup?: number | undefined;
  /** Solo formato "grupos": equipos de cada grupo (índice 0 = Grupo A). */
  groups?: string[][] | undefined;
}

/** "en-vivo" se muestra como "En juego". */
export type MatchStatus =
  "programado" | "en-vivo" | "descanso" | "finalizado" | "suspendido" | "cancelado";
/** liga: jornada de liga · grupo: fase de grupos · eliminatoria: llaves. */
export type MatchStage = "liga" | "grupo" | "eliminatoria";
export interface Match {
  id: string;
  tournamentId: string;
  stage: MatchStage;
  round: number; // jornada (liga/grupo) o ronda de la eliminatoria
  group?: number | undefined; // índice del grupo (stage "grupo")
  homeId: string;
  awayId: string;
  date: string;
  time: string;
  venue: string;
  status: MatchStatus;
  /** Marcador calculado a partir de los eventos de gol (no se edita a mano). */
  homeGoals?: number | undefined;
  awayGoals?: number | undefined;
  /** Penales (solo eliminatorias empatadas). */
  homePenalties?: number | undefined;
  awayPenalties?: number | undefined;
  notes: string;
  /** Convocados de cada equipo (futura tabla MatchSquads). */
  homeSquad: string[];
  awaySquad: string[];
  /** Árbitro/planillero asignado (User.id); solo él gestiona el partido además de admin/organizador. */
  refereeId?: string | undefined;
}

/** Roles de la plataforma (futura tabla Roles). */
export type Role = "admin" | "organizador" | "delegado" | "arbitro" | "publico";
export interface UserPreferences {
  /** Torneo que se muestra por defecto en Clasificación y Estadísticas. */
  defaultTournamentId?: string | undefined;
}
/** Usuario (futura tabla Users). Sin contraseñas: la autenticación real será del backend. */
export interface User {
  id: string;
  name: string; // nombre visible
  email: string; // único; lo administra un administrador
  photoUrl?: string | undefined;
  active: boolean; // los usuarios se desactivan, no se eliminan
  teamId?: string | undefined; // equipo del delegado (uno por delegado)
  preferences: UserPreferences;
}
/** Relación usuario-rol (futura tabla UserRoles). Un usuario puede tener varios roles. */
export interface UserRole {
  userId: string;
  role: Role;
}

export type MatchEventType = "gol" | "autogol" | "amarilla" | "roja" | "sustitucion";
/** Evento de partido (futura tabla MatchEvents). Fuente de verdad del marcador y de las estadísticas. */
export interface MatchEvent {
  id: string;
  matchId: string;
  type: MatchEventType;
  minute: number;
  teamId: string; // equipo del jugador protagonista
  playerId: string; // goleador, amonestado o jugador que sale
  assistPlayerId?: string | undefined; // solo "gol"
  playerInId?: string | undefined; // solo "sustitucion": jugador que entra
}

/** Sanción manual registrada por el organizador (futura tabla Sanctions). Es informativa: no bloquea convocatorias. */
export interface Sanction {
  id: string;
  playerId: string;
  /** Equipo del jugador al registrar la sanción (el historial no cambia si luego se transfiere). */
  teamId?: string | undefined;
  tournamentId: string;
  matches: number; // partidos de suspensión
  reason: string;
  date: string; // ISO yyyy-mm-dd
}

export type FineStatus = "pendiente" | "pagada";
/** Multa manual a un jugador o a un equipo (futura tabla Fines). Monto en CLP, sin cobros reales. */
export interface Fine {
  id: string;
  playerId?: string | undefined; // multa a un jugador…
  teamId?: string | undefined; // …o a un equipo (exactamente uno)
  amount: number;
  reason: string;
  date: string;
  status: FineStatus;
}

export type Errors<T> = Partial<Record<keyof T, string>>;
export type Result<T> = { ok: true; item: T } | { ok: false; errors: Errors<T> };

export const positionLabel: Record<Position, string> = {
  POR: "Portero",
  DEF: "Defensa",
  MED: "Mediocampista",
  DEL: "Delantero",
};
