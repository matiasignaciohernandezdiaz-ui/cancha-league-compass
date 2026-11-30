// Lecturas reales de equipos, jugadores, temporadas y torneos (bloque 4). Solo GET: las escrituras
// siguen en el store hasta integrarlas. La visibilidad la decide el servidor con la sesión: torneos en
// borrador solo con tournament.viewDraft y birthDate solo con personal.view.
import type { Player, Season, TeamRecord, Tournament } from "@/features/league/types";
import type { HttpClient } from "./http";
import type {
  PagedResult,
  PlayerDto,
  PlayerQuery,
  RefereeDto,
  SeasonDto,
  TeamDto,
  TeamQuery,
  TournamentDto,
  TournamentQuery,
} from "./contracts";

/** Máximo de pageSize que admite el backend. */
export const MAX_PAGE_SIZE = 100;
/** Tope de seguridad: 100 páginas de 100 jugadores. */
const MAX_PAGES = 100;

const query = (q: object) => q as Record<string, string | number | boolean | undefined>;

export const fetchTeams = (http: HttpClient, q: TeamQuery = {}) =>
  http.request<TeamDto[]>("GET", "/teams", { query: query(q) });

export const fetchSeasons = (http: HttpClient) => http.request<SeasonDto[]>("GET", "/seasons");

export const fetchTournaments = (http: HttpClient, q: TournamentQuery = {}) =>
  http.request<TournamentDto[]>("GET", "/tournaments", { query: query(q) });

/** Árbitros activos (solo con match.schedule: sin permiso el servidor responde 403 y lo audita). */
export const fetchReferees = (http: HttpClient) =>
  http.request<RefereeDto[]>("GET", "/users/referees");

export const fetchPlayersPage = (http: HttpClient, q: PlayerQuery = {}) =>
  http.request<PagedResult<PlayerDto>>("GET", "/players", { query: query(q) });

/** Todas las páginas de jugadores (las pantallas filtran y ordenan sobre la lista completa). */
export async function fetchAllPlayers(
  http: HttpClient,
  q: Omit<PlayerQuery, "page" | "pageSize"> = {},
) {
  const items: PlayerDto[] = [];
  for (let page = 1; page <= MAX_PAGES; page++) {
    const r = await fetchPlayersPage(http, { ...q, page, pageSize: MAX_PAGE_SIZE });
    items.push(...r.items);
    if (r.items.length === 0 || items.length >= r.total) break;
  }
  return items;
}

// El servidor omite los campos opcionales vacíos; el modelo de la interfaz los espera con su valor neutro.
export const toTeam = (t: TeamDto): TeamRecord => t;
export const toPlayer = (p: PlayerDto): Player => ({ ...p, birthDate: p.birthDate ?? "" });
export const toSeason = (s: SeasonDto): Season => s;
export const toTournament = (t: TournamentDto): Tournament => t;
