// Modelos compartidos de la liga. Alineados con los futuros DTO de la API ASP.NET Core / SQL Server.
// Las relaciones se guardan solo por id (teamId, seasonId, tournamentId) para no duplicar datos.

export type Position = "POR" | "DEF" | "MED" | "DEL";
export type PlayerStatus = "activo" | "lesionado" | "suspendido";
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
  birthDate: string;
  photoUrl?: string | undefined;
  status: PlayerStatus;
  stats: PlayerStats;
}

export type SeasonStatus = "planificada" | "en-curso" | "finalizada";
export interface Season {
  id: string;
  name: string;
  startDate: string;
  endDate: string;
  status: SeasonStatus;
}

export type TournamentStatus = "borrador" | "inscripciones" | "en-curso" | "finalizado";
export type TournamentFormat = "liga" | "copa";
export interface Tournament {
  id: string;
  name: string;
  description: string;
  seasonId: string;
  format: TournamentFormat;
  startDate: string;
  endDate: string;
  status: TournamentStatus;
  teamIds: string[]; // inscripciones
}

export type MatchStatus = "programado" | "en-vivo" | "finalizado" | "suspendido";
export interface Match {
  id: string;
  tournamentId: string;
  round: number;
  homeId: string;
  awayId: string;
  date: string;
  time: string;
  venue: string;
  status: MatchStatus;
  homeGoals?: number | undefined;
  awayGoals?: number | undefined;
}

export type Errors<T> = Partial<Record<keyof T, string>>;
export type Result<T> = { ok: true; item: T } | { ok: false; errors: Errors<T> };

export const positionLabel: Record<Position, string> = {
  POR: "Portero",
  DEF: "Defensa",
  MED: "Mediocampista",
  DEL: "Delantero",
};
