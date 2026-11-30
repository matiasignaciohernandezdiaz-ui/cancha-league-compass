// Datos calculados con doble fuente: en modo demo se derivan localmente del store; en modo api se
// leen del backend, que aplica las reglas y la visibilidad según la sesión (no se recalculan aquí).
import { useMemo } from "react";
import {
  useMutation,
  useQueries,
  useQuery,
  useQueryClient,
  type UseQueryResult,
} from "@tanstack/react-query";
import { toast } from "sonner";
import { errorText } from "./remote-status";
import { queryKeys } from "@/api/query-keys";
import type { StatsQuery } from "@/api/contracts";
import {
  fetchAllFines,
  fetchAllSanctions,
  fetchDashboard,
  fetchNotifications,
  fetchPlayerStats,
  fetchStandings,
  fetchTeamStats,
  markNotificationsRead as postNotificationsRead,
  toGroupRows,
  toMatch,
  toPlayerStats,
  toSanctionRecord,
  toStandingRow,
  toTeamPerformance,
  type ServerSanction,
} from "@/api/derived-reads";
import { fetchReferees } from "@/api/league-reads";
import { fetchMatchEvents } from "@/api/league-writes";
import { useAuth } from "@/features/auth/auth-state";
import { useCan, useVisibleMatches, useVisibleTournaments } from "@/features/auth/useCan";
import type { StandingRow } from "@/features/standings/compute";
import { autoSanctions, manualRecords } from "./discipline-rules";
import { groupStandings } from "./fixtures";
import { notificationsFor, type AppNotification } from "./notifications";
import {
  dashboardSummary,
  isPlayed,
  scopeMatches,
  standingsFor,
  statsByPlayer,
  teamPerformance,
  type StatsScope,
  type TeamPerformance,
} from "./selectors";
import { useLeague } from "./store";
import type { Fine, Match, PlayerStats, Tournament } from "./types";

/** Estado de una lectura del servidor para mostrar carga, error y reintento (en demo: listo). */
export interface ServerState {
  loading: boolean;
  error: string | undefined;
  retry: () => void;
}

/** Sin datos utilizables todavía: no deben mostrarse ceros ni listas vacías. */
export const isBusy = (s: ServerState) => s.loading || !!s.error;

export const ALL_SCOPE: StatsScope = { tournamentId: "todos", seasonId: "todas" };

const READY: ServerState = { loading: false, error: undefined, retry: () => {} };

function stateOf(queries: UseQueryResult[]): ServerState {
  const failed = queries.find((q) => q.isError);
  return {
    loading: !failed && queries.some((q) => q.isPending),
    error: failed ? errorText(failed.error) : undefined,
    retry: () => {
      for (const q of queries) if (q.isError) void q.refetch();
    },
  };
}

/**
 * Cliente y clave de sesión cuando la fuente es el backend; `undefined` en modo demo. Mientras la
 * sesión se recupera (`ready: false`) no se pide nada y las lecturas quedan en carga.
 */
function useApi() {
  const auth = useAuth();
  if (auth.mode !== "api") return undefined;
  const ready = auth.status === "ready";
  return {
    http: auth.http,
    ready,
    viewer: auth.user?.id ?? "publico",
    signedIn: ready && !!auth.user,
  };
}

export const toStatsQuery = (s: StatsScope): StatsQuery => ({
  ...(s.tournamentId !== "todos" ? { tournamentId: s.tournamentId } : {}),
  ...(s.seasonId !== "todas" ? { seasonId: s.seasonId } : {}),
});

// ---------- Clasificación ----------

export interface StandingsData extends ServerState {
  /** Tabla general (en api solo la entrega el servidor para ligas). */
  rows: StandingRow[];
  groups: StandingRow[][];
  /** Partidos de la fase eliminatoria en orden de llave. */
  knockout: Match[];
}

export function useStandings(t: Tournament | undefined): StandingsData {
  const api = useApi();
  const { matches } = useLeague();
  const q = useQuery({
    queryKey: queryKeys.tournaments.standings(t?.id ?? "", api?.viewer),
    queryFn: () => fetchStandings(api!.http, t!.id),
    enabled: !!api?.ready && !!t,
  });
  if (!t) return { ...READY, rows: [], groups: [], knockout: [] };
  if (!api) {
    const knockout = matches
      .filter((m) => m.tournamentId === t.id && m.stage === "eliminatoria")
      .sort((a, b) => (a.date + a.time).localeCompare(b.date + b.time));
    return {
      ...READY,
      rows: standingsFor(t, matches),
      groups: t.format === "grupos" ? groupStandings(t, matches) : [],
      knockout,
    };
  }
  const data = q.data;
  const rows = data?.rows ?? [];
  return {
    ...stateOf([q]),
    rows: t.format === "liga" ? rows.map(toStandingRow) : [],
    groups: t.format === "grupos" ? toGroupRows(rows) : [],
    knockout: (data?.rounds ?? []).flatMap((r) => r.matches.map(toMatch)),
  };
}

// ---------- Estadísticas ----------

export interface StatsData extends ServerState {
  players: Map<string, PlayerStats>;
  teams: TeamPerformance[];
  played: number;
  goals: number;
}

export function useStatsData(scope: StatsScope): StatsData {
  const api = useApi();
  const { teams, events, matches: all } = useLeague();
  const tournaments = useVisibleTournaments();
  const query = toStatsQuery(scope);
  const playersQ = useQuery({
    queryKey: queryKeys.stats.players(query, api?.viewer),
    queryFn: () => fetchPlayerStats(api!.http, query),
    enabled: !!api?.ready,
  });
  const teamsQ = useQuery({
    queryKey: queryKeys.stats.teams(query, api?.viewer),
    queryFn: () => fetchTeamStats(api!.http, query),
    enabled: !!api?.ready,
  });
  const local = useMemo(() => {
    if (api) return undefined;
    const ids = new Set(tournaments.map((t) => t.id));
    const scoped = scopeMatches(
      all.filter((m) => ids.has(m.tournamentId)),
      tournaments,
      scope,
    );
    const played = scoped.filter(isPlayed);
    return {
      players: statsByPlayer(scoped, events),
      teams: teamPerformance(teams, scoped, events),
      played: played.length,
      goals: played.reduce((n, m) => n + m.homeGoals! + m.awayGoals!, 0),
    };
  }, [api, all, tournaments, scope, events, teams]);
  const remote = useMemo(() => {
    const rows = (teamsQ.data ?? []).map(toTeamPerformance);
    return {
      players: toPlayerStats(playersQ.data ?? []),
      teams: rows,
      // Cada partido cuenta una vez por equipo.
      played: rows.reduce((n, r) => n + r.pj, 0) / 2,
      goals: rows.reduce((n, r) => n + r.gf, 0),
    };
  }, [playersQ.data, teamsQ.data]);
  return local ? { ...READY, ...local } : { ...stateOf([playersQ, teamsQ]), ...remote };
}

// ---------- Panel principal ----------

export function useDashboardSummary() {
  const api = useApi();
  const league = useLeague();
  const tournaments = useVisibleTournaments();
  const matches = useVisibleMatches();
  const q = useQuery({
    queryKey: queryKeys.dashboard(api?.viewer),
    queryFn: () => fetchDashboard(api!.http),
    enabled: !!api?.ready,
  });
  if (!api) return { ...READY, summary: dashboardSummary({ ...league, tournaments, matches }) };
  return { ...stateOf([q]), summary: q.data };
}

// ---------- Disciplina ----------

export function useSanctionRecords(scope: StatsScope, playerId?: string) {
  const api = useApi();
  const { matches, events, sanctions, tournaments } = useLeague();
  const visibleIds = useVisibleTournaments().map((t) => t.id);
  const query = { ...toStatsQuery(scope), ...(playerId ? { playerId } : {}) };
  const q = useQuery({
    queryKey: queryKeys.sanctions.list(query, api?.viewer),
    queryFn: () => fetchAllSanctions(api!.http, query),
    enabled: !!api?.ready,
  });
  const records = ((): ServerSanction[] => {
    if (api) return (q.data ?? []).map(toSanctionRecord);
    const visible = new Set(visibleIds);
    const inScope = (id: string) =>
      (scope.tournamentId === "todos" || scope.tournamentId === id) &&
      (scope.seasonId === "todas" ||
        tournaments.find((t) => t.id === id)?.seasonId === scope.seasonId);
    const scoped = scopeMatches(matches, tournaments, scope);
    return [...autoSanctions(scoped, events), ...manualRecords(sanctions)].filter(
      (s) =>
        inScope(s.tournamentId) &&
        visible.has(s.tournamentId) &&
        (!playerId || s.playerId === playerId),
    );
  })();
  return {
    ...(api ? stateOf([q]) : READY),
    records: [...records].sort((a, b) => b.date.localeCompare(a.date)),
  };
}

/** Multas visibles para la sesión: en api las filtra el servidor; en demo, los permisos locales. */
export function useVisibleFines() {
  const api = useApi();
  const { fines, players, currentUser } = useLeague();
  const canDo = useCan();
  // Sin permiso el servidor responde 403 y lo audita: no se pide.
  const allowed =
    !!api?.signedIn &&
    (canDo("fines.view") ||
      (!!currentUser?.teamId && canDo("fines.view", { teamId: currentUser.teamId })));
  const q = useQuery({
    queryKey: queryKeys.fines.list(api?.viewer ?? "publico"),
    queryFn: () => fetchAllFines(api!.http),
    enabled: allowed,
  });
  if (api)
    return {
      ...(allowed ? stateOf([q]) : { ...READY, loading: !api.ready }),
      fines: (q.data ?? []) as Fine[],
    };
  const teamOf = (f: Fine) => f.teamId ?? players.find((p) => p.id === f.playerId)?.teamId;
  return { ...READY, fines: fines.filter((f) => canDo("fines.view", { teamId: teamOf(f) })) };
}

// ---------- Partidos ----------

/** Eventos de un partido (en api se leen solo al abrirlo). */
export function useMatchEvents(matchId: string) {
  const api = useApi();
  const { events } = useLeague();
  const q = useQuery({
    queryKey: queryKeys.matches.events(matchId, api?.viewer),
    queryFn: () => fetchMatchEvents(api!.http, matchId),
    enabled: !!api?.ready,
  });
  return api
    ? { ...stateOf([q]), events: q.data ?? [] }
    : { ...READY, events: events.filter((e) => e.matchId === matchId) };
}

/** Eventos de varios partidos en una sola lista (en api, una lectura por partido). */
export function useEventsOf(matchIds: string[]) {
  const api = useApi();
  const { events } = useLeague();
  const queries = useQueries({
    queries: (api ? matchIds : []).map((id) => ({
      queryKey: queryKeys.matches.events(id, api?.viewer),
      queryFn: () => fetchMatchEvents(api!.http, id),
      enabled: !!api?.ready,
    })),
  });
  return api
    ? { ...stateOf(queries), events: queries.flatMap((q) => q.data ?? []) }
    : { ...READY, events };
}

/** Árbitros asignables y nombre del asignado (el servidor solo da la lista a quien programa). */
export function useReferees() {
  const api = useApi();
  const { users, referees, currentUser } = useLeague();
  const allowed = useCan()("match.schedule");
  const q = useQuery({
    queryKey: queryKeys.users.referees(api?.viewer ?? "publico"),
    queryFn: () => fetchReferees(api!.http),
    enabled: !!api?.signedIn && allowed,
  });
  const list = api ? (q.data ?? []) : referees;
  const known = api ? [...list, ...(currentUser ? [currentUser] : [])] : users;
  return {
    ...(api && (allowed || !api.ready) ? stateOf([q]) : READY),
    referees: list,
    /** Sin acceso a la lista se sabe que hay árbitro, pero no su nombre. */
    nameOf: (id: string | undefined) =>
      id ? (known.find((u) => u.id === id)?.name ?? "asignado") : undefined,
  };
}

// ---------- Notificaciones ----------

export interface NotificationItem extends AppNotification {
  read: boolean;
}

const today = () => new Date().toISOString().slice(0, 10);

export function useNotifications() {
  const api = useApi();
  const league = useLeague();
  const { actor, currentUser, notificationsRead, markNotificationsRead } = league;
  const client = useQueryClient();
  const key = queryKeys.notifications(api?.viewer);
  const q = useQuery({
    queryKey: key,
    queryFn: () => fetchNotifications(api!.http),
    enabled: !!api?.ready,
  });
  const mark = useMutation({
    mutationFn: (ids: string[]) => postNotificationsRead(api!.http, ids),
    onMutate: async (ids) => {
      // Una lectura en curso no debe pisar el cambio inmediato.
      await client.cancelQueries({ queryKey: key });
      const set = new Set(ids);
      client.setQueryData<NotificationItem[]>(key, (old) =>
        old?.map((n) => (set.has(n.id) ? { ...n, read: true } : n)),
      );
    },
    onError: (e) => toast.error("No se pudieron marcar como leídas", { description: errorText(e) }),
    onSettled: () => client.invalidateQueries({ queryKey: key }),
  });
  const local = useMemo(
    () => (api ? [] : notificationsFor(actor, league, today())),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [
      api,
      actor,
      league.matches,
      league.tournaments,
      league.teams,
      league.players,
      league.events,
      league.sanctions,
      league.fines,
    ],
  );
  if (api)
    return {
      ...stateOf([q]),
      items: (q.data ?? []) as NotificationItem[],
      // Sin sesión el servidor no guarda lecturas: no hay nada que marcar.
      markRead: (ids: string[]) => {
        if (api.signedIn && ids.length) mark.mutate(ids);
      },
    };
  const read = new Set(notificationsRead[currentUser?.id ?? "publico"] ?? []);
  return {
    ...READY,
    items: local.map((n) => ({ ...n, read: read.has(n.id) })),
    markRead: markNotificationsRead,
  };
}
