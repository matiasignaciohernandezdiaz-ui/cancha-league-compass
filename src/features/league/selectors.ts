// Lecturas derivadas de los datos de la liga (funciones puras, sin estado).
// Todo número que muestra la app sale de aquí para que Dashboard, Equipos y Clasificación coincidan.
import { computeStandings, type StandingRow } from "@/features/standings/compute";
import type {
  Match,
  MatchEvent,
  Player,
  PlayerStats,
  PlayerStatus,
  Position,
  TeamRecord,
  Tournament,
  TournamentFormat,
  TournamentStatus,
} from "./types";

export interface LeagueData {
  teams: TeamRecord[];
  players: Player[];
  tournaments: Tournament[];
  matches: Match[];
  events: MatchEvent[];
}

export const isPlayed = (m: Match) =>
  m.status === "finalizado" && m.homeGoals !== undefined && m.awayGoals !== undefined;
const byDateAsc = (a: Match, b: Match) => (a.date + a.time).localeCompare(b.date + b.time);

export const rosterOf = (players: Player[], teamId: string) =>
  players.filter((p) => p.teamId === teamId).sort((a, b) => a.number - b.number);

export const fullName = (p: Pick<Player, "firstName" | "lastName">) =>
  `${p.firstName} ${p.lastName}`;
const fold = (s: string) =>
  s
    .toLocaleLowerCase("es")
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "");

export interface PlayerFilter {
  q: string;
  teamId: string | "todos";
  position: Position | "todas";
  status: PlayerStatus | "todos";
}

/** Búsqueda por nombre (sin tildes) y filtros; ordena por apellido. */
export function filterPlayers(players: Player[], f: PlayerFilter) {
  const q = fold(f.q.trim());
  return players
    .filter(
      (p) =>
        (f.teamId === "todos" || p.teamId === f.teamId) &&
        (f.position === "todas" || p.position === f.position) &&
        (f.status === "todos" || p.status === f.status) &&
        (!q || fold(fullName(p)).includes(q)),
    )
    .sort(
      (a, b) =>
        a.lastName.localeCompare(b.lastName, "es") || a.firstName.localeCompare(b.firstName, "es"),
    );
}

export interface TournamentFilter {
  q: string;
  seasonId: string | "todas";
  format: TournamentFormat | "todos";
  status: TournamentStatus | "todos";
}

/** Búsqueda por nombre y filtros; más recientes primero. */
export function filterTournaments(tournaments: Tournament[], f: TournamentFilter) {
  const q = fold(f.q.trim());
  return tournaments
    .filter(
      (t) =>
        (f.seasonId === "todas" || t.seasonId === f.seasonId) &&
        (f.format === "todos" || t.format === f.format) &&
        (f.status === "todos" || t.status === f.status) &&
        (!q || fold(t.name).includes(q)),
    )
    .sort((a, b) => b.startDate.localeCompare(a.startDate));
}

/** Partidos del torneo ordenados por fecha y hora. */
export const tournamentMatches = (matches: Match[], tournamentId: string) =>
  matches.filter((m) => m.tournamentId === tournamentId).sort(byDateAsc);

/** Estadísticas del torneo calculadas solo con partidos finalizados. */
export function tournamentStats(matches: Match[], tournamentId: string) {
  const own = matches.filter((m) => m.tournamentId === tournamentId);
  const played = own.filter(isPlayed);
  const goals = played.reduce((n, m) => n + m.homeGoals! + m.awayGoals!, 0);
  const biggest = [...played].sort(
    (a, b) =>
      Math.abs(b.homeGoals! - b.awayGoals!) - Math.abs(a.homeGoals! - a.awayGoals!) ||
      b.homeGoals! + b.awayGoals! - (a.homeGoals! + a.awayGoals!),
  )[0];
  return {
    total: own.length,
    played: played.length,
    pending: own.length - played.length,
    goals,
    avgGoals: played.length ? goals / played.length : 0,
    homeWins: played.filter((m) => m.homeGoals! > m.awayGoals!).length,
    draws: played.filter((m) => m.homeGoals === m.awayGoals).length,
    awayWins: played.filter((m) => m.homeGoals! < m.awayGoals!).length,
    biggestWin: biggest && biggest.homeGoals !== biggest.awayGoals ? biggest : undefined,
  };
}

/** Partidos de un equipo, del más reciente al más antiguo. */
export const teamMatches = (matches: Match[], teamId: string) =>
  matches
    .filter((m) => m.homeId === teamId || m.awayId === teamId)
    .sort(byDateAsc)
    .reverse();

/** Rendimiento acumulado de un equipo en todos sus partidos finalizados. */
export function teamRecord(teams: TeamRecord[], matches: Match[], teamId: string): StandingRow {
  const row = computeStandings(
    teams.map((t) => t.id),
    matches,
  ).find((r) => r.teamId === teamId);
  return row ?? { teamId, pj: 0, g: 0, e: 0, p: 0, gf: 0, gc: 0, dg: 0, pts: 0, form: [] };
}

/** Torneo de referencia del panel: la liga en curso; si no hay, cualquier torneo en curso. */
export const mainTournament = (tournaments: Tournament[]) =>
  tournaments.find((t) => t.status === "en-curso" && t.format === "liga") ??
  tournaments.find((t) => t.status === "en-curso");

export const standingsFor = (tournament: Tournament, matches: Match[]) =>
  computeStandings(
    tournament.teamIds,
    matches.filter((m) => m.tournamentId === tournament.id),
  );

/** Próxima fecha pendiente del torneo (o la última si ya terminó). */
export function currentRound(tournament: Tournament, matches: Match[]) {
  const own = matches.filter((m) => m.tournamentId === tournament.id);
  const pending = own.filter((m) => !isPlayed(m)).map((m) => m.round);
  if (pending.length) return Math.min(...pending);
  return own.length ? Math.max(...own.map((m) => m.round)) : undefined;
}

/** Cantidad de fechas programadas del torneo. */
export function totalRounds(tournament: Tournament, matches: Match[]) {
  const rounds = matches.filter((m) => m.tournamentId === tournament.id).map((m) => m.round);
  return rounds.length ? Math.max(...rounds) : 0;
}

const upcomingStatuses: Match["status"][] = ["programado", "en-vivo", "descanso"];

export const upcomingMatches = (matches: Match[], n: number) =>
  matches
    .filter((m) => upcomingStatuses.includes(m.status))
    .sort(byDateAsc)
    .slice(0, n);

export const recentResults = (matches: Match[], n: number) =>
  matches.filter(isPlayed).sort(byDateAsc).reverse().slice(0, n);

const emptyStats = (): PlayerStats => ({ matches: 0, goals: 0, assists: 0, yellow: 0, red: 0 });

/**
 * Estadísticas de todos los jugadores derivadas de convocatorias y eventos.
 * Partidos jugados = partidos finalizados en los que fue convocado.
 */
export function statsByPlayer(matches: Match[], events: MatchEvent[]) {
  const map = new Map<string, PlayerStats>();
  const get = (id: string) => map.get(id) ?? (map.set(id, emptyStats()), map.get(id)!);
  const finished = new Set<string>();
  for (const m of matches) {
    if (m.status !== "finalizado") continue;
    finished.add(m.id);
    for (const id of [...m.homeSquad, ...m.awaySquad]) get(id).matches++;
  }
  for (const e of events) {
    if (!finished.has(e.matchId)) continue; // solo cuentan partidos finalizados (como la tabla)
    if (e.type === "gol") {
      get(e.playerId).goals++;
      if (e.assistPlayerId) get(e.assistPlayerId).assists++;
    }
    if (e.type === "amarilla") get(e.playerId).yellow++;
    if (e.type === "roja") get(e.playerId).red++;
  }
  return map;
}

export const statsOf = (map: Map<string, PlayerStats>, playerId: string) =>
  map.get(playerId) ?? emptyStats();

/** Goleadores (goles de eventos; los autogoles no cuentan). */
export function topScorers(players: Player[], matches: Match[], events: MatchEvent[], n: number) {
  const stats = statsByPlayer(matches, events);
  return players
    .map((p) => ({ player: p, goals: statsOf(stats, p.id).goals }))
    .filter((x) => x.goals > 0)
    .sort((a, b) => b.goals - a.goals || a.player.lastName.localeCompare(b.player.lastName, "es"))
    .slice(0, n);
}

export interface StatsScope {
  tournamentId: string | "todos";
  seasonId: string | "todas";
}

/** Partidos dentro del alcance (torneo y/o temporada). Base de todas las estadísticas filtradas. */
export function scopeMatches(matches: Match[], tournaments: Tournament[], s: StatsScope) {
  return matches.filter((m) => {
    if (s.tournamentId !== "todos" && m.tournamentId !== s.tournamentId) return false;
    if (s.seasonId === "todas") return true;
    return tournaments.find((t) => t.id === m.tournamentId)?.seasonId === s.seasonId;
  });
}

/** Eventos de partidos finalizados dentro de un conjunto de partidos. */
export const eventsOfFinished = (matches: Match[], events: MatchEvent[]) => {
  const ids = new Set(matches.filter((m) => m.status === "finalizado").map((m) => m.id));
  return events.filter((e) => ids.has(e.matchId));
};

export type PlayerStatKey = keyof PlayerStats;

/** Ranking de jugadores por una estadística (solo valores > 0), desempate por apellido. */
export function leaders(
  players: Player[],
  stats: Map<string, PlayerStats>,
  key: PlayerStatKey,
  n: number,
) {
  return players
    .map((player) => ({ player, value: statsOf(stats, player.id)[key] }))
    .filter((x) => x.value > 0)
    .sort((a, b) => b.value - a.value || a.player.lastName.localeCompare(b.player.lastName, "es"))
    .slice(0, n);
}

/** Goleadores de un torneo (eventos de sus partidos finalizados). */
export const tournamentScorers = (
  players: Player[],
  matches: Match[],
  events: MatchEvent[],
  tournamentId: string,
  n: number,
) => {
  const own = matches.filter((m) => m.tournamentId === tournamentId);
  return leaders(players, statsByPlayer(own, events), "goals", n);
};

export interface TeamPerformance extends StandingRow {
  yellow: number;
  red: number;
  cleanSheets: number;
  winRate: number; // % de victorias
}

/** Rendimiento de los equipos en un conjunto de partidos (tabla + tarjetas + vallas invictas). */
export function teamPerformance(teams: TeamRecord[], matches: Match[], events: MatchEvent[]) {
  const rows = computeStandings(
    teams.map((t) => t.id),
    matches,
  );
  const played = matches.filter(isPlayed);
  const evs = eventsOfFinished(matches, events);
  return rows
    .map((r): TeamPerformance => ({
      ...r,
      yellow: evs.filter((e) => e.teamId === r.teamId && e.type === "amarilla").length,
      red: evs.filter((e) => e.teamId === r.teamId && e.type === "roja").length,
      cleanSheets: played.filter(
        (m) =>
          (m.homeId === r.teamId && m.awayGoals === 0) ||
          (m.awayId === r.teamId && m.homeGoals === 0),
      ).length,
      winRate: r.pj ? Math.round((r.g / r.pj) * 100) : 0,
    }))
    .filter((r) => r.pj > 0);
}

/** Eventos de un jugador (como protagonista, asistente o jugador que entra), más recientes primero. */
export const playerEvents = (events: MatchEvent[], playerId: string) =>
  events.filter(
    (e) => e.playerId === playerId || e.assistPlayerId === playerId || e.playerInId === playerId,
  );

/** ¿El jugador tiene historial (eventos o convocatorias en partidos finalizados)? */
export const playerHasHistory = (matches: Match[], events: MatchEvent[], playerId: string) =>
  playerEvents(events, playerId).length > 0 ||
  matches.some(
    (m) =>
      m.status === "finalizado" &&
      (m.homeSquad.includes(playerId) || m.awaySquad.includes(playerId)),
  );

export type MatchView = "proximos" | "jugados" | "suspendidos" | "todos";
const viewStatuses: Record<MatchView, Match["status"][] | null> = {
  proximos: upcomingStatuses,
  jugados: ["finalizado"],
  suspendidos: ["suspendido", "cancelado"],
  todos: null,
};

export interface MatchFilter {
  q: string;
  view: MatchView;
  tournamentId: string | "todos";
  seasonId: string | "todas";
  teamId: string | "todos";
  date: string; // "" = cualquier fecha
}

/** Filtros del módulo Partidos. Próximos en orden ascendente; el resto, más recientes primero. */
export function filterMatches(
  matches: Match[],
  f: MatchFilter,
  lookup: { tournaments: Tournament[]; teams: TeamRecord[] },
) {
  const q = fold(f.q.trim());
  const statuses = viewStatuses[f.view];
  const teamName = (id: string) => lookup.teams.find((t) => t.id === id)?.name ?? "";
  const seasonOf = (id: string) => lookup.tournaments.find((t) => t.id === id)?.seasonId;
  const list = matches.filter(
    (m) =>
      (!statuses || statuses.includes(m.status)) &&
      (f.tournamentId === "todos" || m.tournamentId === f.tournamentId) &&
      (f.seasonId === "todas" || seasonOf(m.tournamentId) === f.seasonId) &&
      (f.teamId === "todos" || m.homeId === f.teamId || m.awayId === f.teamId) &&
      (!f.date || m.date === f.date) &&
      (!q || fold(`${teamName(m.homeId)} ${teamName(m.awayId)} ${m.venue}`).includes(q)),
  );
  list.sort(byDateAsc);
  return f.view === "proximos" ? list : list.reverse();
}

export function dashboardSummary({ teams, players, tournaments, matches }: LeagueData) {
  const played = matches.filter(isPlayed);
  const active = tournaments.filter((t) => t.status === "en-curso");
  return {
    teams: teams.length,
    activeTeams: teams.filter((t) => t.status === "activo").length,
    players: players.length,
    activeTournaments: active.length,
    activeTournamentNames: active.map((t) => t.name),
    matchesPlayed: played.length,
    goals: played.reduce((n, m) => n + m.homeGoals! + m.awayGoals!, 0),
  };
}

const mondayOf = (iso: string) => {
  const d = new Date(iso + "T12:00:00");
  d.setDate(d.getDate() - ((d.getDay() + 6) % 7));
  return d.toISOString().slice(0, 10);
};

/** Partidos y goles por semana (lunes a domingo) de los partidos finalizados. */
export function weeklyActivity(matches: Match[]) {
  const weeks = new Map<string, { partidos: number; goles: number }>();
  for (const m of matches.filter(isPlayed)) {
    const w = weeks.get(mondayOf(m.date)) ?? { partidos: 0, goles: 0 };
    w.partidos++;
    w.goles += m.homeGoals! + m.awayGoals!;
    weeks.set(mondayOf(m.date), w);
  }
  return [...weeks.entries()]
    .sort(([a], [b]) => a.localeCompare(b))
    .map(([week, v]) => ({
      week: new Date(week + "T12:00:00").toLocaleDateString("es-CL", {
        day: "2-digit",
        month: "short",
      }),
      ...v,
    }));
}

/** Registros que dependen de un equipo (para advertir antes de eliminarlo). */
export function teamAssociations(
  { players, tournaments, matches }: Pick<LeagueData, "players" | "tournaments" | "matches">,
  teamId: string,
) {
  return {
    players: players.filter((p) => p.teamId === teamId).length,
    matches: matches.filter((m) => m.homeId === teamId || m.awayId === teamId).length,
    tournaments: tournaments.filter((t) => t.teamIds.includes(teamId)).map((t) => t.name),
  };
}

/** Elimina un equipo y lo que depende de él (equivalente a las FK de la base de datos). */
export function removeTeam(data: LeagueData, teamId: string): LeagueData {
  const matches = data.matches.filter((m) => m.homeId !== teamId && m.awayId !== teamId);
  const kept = new Set(matches.map((m) => m.id));
  return {
    teams: data.teams.filter((t) => t.id !== teamId),
    players: data.players.filter((p) => p.teamId !== teamId),
    matches,
    events: data.events.filter((e) => kept.has(e.matchId)),
    tournaments: data.tournaments.map((t) =>
      t.teamIds.includes(teamId)
        ? {
            ...t,
            teamIds: t.teamIds.filter((x) => x !== teamId),
            groups: t.groups?.map((g) => g.filter((x) => x !== teamId)),
          }
        : t,
    ),
  };
}
