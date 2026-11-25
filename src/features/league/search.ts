// Búsqueda global (función pura). Solo busca en campos públicos (nombres, entrenador, sede, torneo)
// y respeta la visibilidad del rol: los torneos en borrador y sus partidos no aparecen para quien
// no puede verlos. Nunca usa fecha de nacimiento, multas ni observaciones.
import { norm } from "./validation";
import { visibleTournament, type Actor } from "./permissions";
import type { Match, Player, TeamRecord, Tournament } from "./types";

export type SearchKind = "equipo" | "jugador" | "partido" | "torneo";
export interface SearchResult {
  kind: SearchKind;
  id: string;
  title: string;
  subtitle: string;
}
export interface SearchData {
  teams: TeamRecord[];
  players: Player[];
  matches: Match[];
  tournaments: Tournament[];
}

export const MIN_QUERY = 2;
export const PER_GROUP = 5;

export function globalSearch(query: string, actor: Actor, data: SearchData): SearchResult[] {
  const q = norm(query);
  if (q.length < MIN_QUERY) return [];
  const has = (...fields: (string | undefined)[]) => fields.some((f) => f && norm(f).includes(q));
  const team = (id: string) => data.teams.find((t) => t.id === id);
  const tournaments = data.tournaments.filter((t) => visibleTournament(actor, t));
  const visible = new Set(tournaments.map((t) => t.id));

  const teams = data.teams
    .filter((t) => has(t.name, t.short, t.coach))
    .slice(0, PER_GROUP)
    .map<SearchResult>((t) => ({
      kind: "equipo",
      id: t.id,
      title: t.name,
      subtitle: t.coach || "Sin entrenador",
    }));
  const players = data.players
    .filter((p) => has(`${p.firstName} ${p.lastName}`))
    .slice(0, PER_GROUP)
    .map<SearchResult>((p) => ({
      kind: "jugador",
      id: p.id,
      title: `${p.firstName} ${p.lastName}`,
      subtitle: `${team(p.teamId)?.name ?? "Sin equipo"} · #${p.number}`,
    }));
  const matches = data.matches
    .filter((m) => visible.has(m.tournamentId))
    .filter((m) => {
      const t = tournaments.find((x) => x.id === m.tournamentId);
      return has(team(m.homeId)?.name, team(m.awayId)?.name, m.venue, t?.name);
    })
    .sort((a, b) => (b.date + b.time).localeCompare(a.date + a.time))
    .slice(0, PER_GROUP)
    .map<SearchResult>((m) => ({
      kind: "partido",
      id: m.id,
      title: `${team(m.homeId)?.name ?? "—"} vs ${team(m.awayId)?.name ?? "—"}`,
      subtitle: `${tournaments.find((t) => t.id === m.tournamentId)?.name ?? ""} · ${m.date}`,
    }));
  const tours = tournaments
    .filter((t) => has(t.name))
    .slice(0, PER_GROUP)
    .map<SearchResult>((t) => ({ kind: "torneo", id: t.id, title: t.name, subtitle: "Torneo" }));
  return [...teams, ...players, ...matches, ...tours];
}
