// Lecturas calculadas por el servidor (bloque 5): clasificación, estadísticas, panel, sanciones, multas
// y notificaciones. Aquí solo se piden y se adaptan al modelo visual; las reglas las aplica el backend.
import type { StandingRow } from "@/features/standings/compute";
import type { Match, PlayerStats } from "@/features/league/types";
import type { SanctionRecord } from "@/features/league/discipline-rules";
import type { TeamPerformance } from "@/features/league/selectors";
import type { HttpClient } from "./http";
import type {
  DashboardSummaryDto,
  FineDto,
  MatchDto,
  NotificationDto,
  PagedResult,
  PlayerStatsDto,
  SanctionDto,
  SanctionQuery,
  StandingRowDto,
  StandingsDto,
  StatsQuery,
  TeamPerformanceDto,
} from "./contracts";
import { MAX_PAGE_SIZE } from "./league-reads";

/** Sanción con el avance que calcula el servidor (en demo se calcula localmente). */
export interface ServerSanction extends SanctionRecord {
  progress?: { served: number; remaining: number; completed: boolean };
}

const MAX_PAGES = 100;
const query = (q: object) => q as Record<string, string | number | boolean | undefined>;

async function allPages<T>(load: (page: number) => Promise<PagedResult<T>>) {
  const items: T[] = [];
  for (let page = 1; page <= MAX_PAGES; page++) {
    const r = await load(page);
    items.push(...r.items);
    if (r.items.length === 0 || items.length >= r.total) break;
  }
  return items;
}

export const fetchStandings = (http: HttpClient, tournamentId: string) =>
  http.request<StandingsDto>("GET", `/tournaments/${encodeURIComponent(tournamentId)}/standings`);

export const fetchPlayerStats = (http: HttpClient, q: StatsQuery = {}) =>
  http.request<PlayerStatsDto[]>("GET", "/stats/players", { query: query(q) });

export const fetchTeamStats = (http: HttpClient, q: StatsQuery = {}) =>
  http.request<TeamPerformanceDto[]>("GET", "/stats/teams", { query: query(q) });

export const fetchDashboard = (http: HttpClient) =>
  http.request<DashboardSummaryDto>("GET", "/dashboard/summary");

export const fetchAllSanctions = (
  http: HttpClient,
  q: Omit<SanctionQuery, "page" | "pageSize"> = {},
) =>
  allPages((page) =>
    http.request<PagedResult<SanctionDto>>("GET", "/sanctions", {
      query: query({ ...q, page, pageSize: MAX_PAGE_SIZE }),
    }),
  );

export const fetchAllFines = (http: HttpClient) =>
  allPages((page) =>
    http.request<PagedResult<FineDto>>("GET", "/fines", {
      query: { page, pageSize: MAX_PAGE_SIZE },
    }),
  );

export const fetchNotifications = (http: HttpClient) =>
  http.request<NotificationDto[]>("GET", "/me/notifications");

const MAX_READ_IDS = 200;

export async function markNotificationsRead(http: HttpClient, ids: string[]) {
  for (let i = 0; i < ids.length; i += MAX_READ_IDS)
    await http.request<void>("POST", "/me/notifications/read", {
      body: { ids: ids.slice(i, i + MAX_READ_IDS) },
    });
}

// ---------- Adaptadores al modelo visual ----------

/** El servidor no entrega la racha (forma): la columna queda vacía en modo api. */
export const toStandingRow = (r: Omit<StandingRowDto, "group">): StandingRow => ({
  teamId: r.teamId,
  pj: r.played,
  g: r.won,
  e: r.drawn,
  p: r.lost,
  gf: r.goalsFor,
  gc: r.goalsAgainst,
  dg: r.goalsFor - r.goalsAgainst,
  pts: r.points,
  form: [],
});

/** Filas por grupo en el orden del servidor (índice = grupo). */
export function toGroupRows(rows: StandingRowDto[]): StandingRow[][] {
  const groups: StandingRow[][] = [];
  for (const r of rows) (groups[r.group ?? 0] ??= []).push(toStandingRow(r));
  return Array.from(groups, (g) => g ?? []);
}

export const toTeamPerformance = (r: TeamPerformanceDto): TeamPerformance => ({
  ...toStandingRow(r),
  yellow: r.yellow,
  red: r.red,
  cleanSheets: r.cleanSheets,
  winRate: r.winRate,
});

export const toMatch = ({ notes, ...m }: MatchDto): Match => ({
  ...m,
  notes: notes ?? "",
});

export const toSanctionRecord = (s: SanctionDto): ServerSanction => ({
  id: s.id,
  kind: s.kind,
  playerId: s.playerId,
  teamId: s.teamId,
  tournamentId: s.tournamentId,
  matchId: s.matchId,
  matches: s.matches,
  reason: s.reason,
  date: s.date,
  progress: { served: s.served, remaining: s.remaining, completed: s.completed },
});

export const toPlayerStats = (rows: PlayerStatsDto[]) =>
  new Map<string, PlayerStats>(
    rows.map((r) => [
      r.playerId,
      { matches: r.matches, goals: r.goals, assists: r.assists, yellow: r.yellow, red: r.red },
    ]),
  );
