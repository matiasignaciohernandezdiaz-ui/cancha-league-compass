import { describe, expect, it } from "vitest";
import {
  initialEvents,
  initialMatches,
  initialPlayers,
  seedScores,
  initialSeasons,
  initialTeams,
  initialTournaments,
} from "./mock-data";
import {
  currentRound,
  dashboardSummary,
  mainTournament,
  recentResults,
  removeTeam,
  rosterOf,
  standingsFor,
  statsByPlayer,
  statsOf,
  teamAssociations,
  teamRecord,
  topScorers,
  upcomingMatches,
  weeklyActivity,
} from "./selectors";

const data = {
  teams: initialTeams,
  players: initialPlayers,
  tournaments: initialTournaments,
  matches: initialMatches,
  events: initialEvents,
};
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;
const halcones = initialTeams[0]!.id;

describe("semilla de demostración", () => {
  it("usa GUID únicos en todas las entidades", () => {
    const ids = [
      ...initialTeams,
      ...initialPlayers,
      ...initialSeasons,
      ...initialTournaments,
      ...initialMatches,
      ...initialEvents,
    ].map((x) => x.id);
    expect(ids.every((id) => GUID.test(id))).toBe(true);
    expect(new Set(ids).size).toBe(ids.length);
  });

  it("solo referencia entidades existentes", () => {
    const teamIds = new Set(initialTeams.map((t) => t.id));
    const seasonIds = new Set(initialSeasons.map((s) => s.id));
    const tournamentIds = new Set(initialTournaments.map((t) => t.id));
    expect(initialPlayers.every((p) => teamIds.has(p.teamId))).toBe(true);
    expect(initialTournaments.every((t) => seasonIds.has(t.seasonId))).toBe(true);
    expect(initialTournaments.every((t) => t.teamIds.every((id) => teamIds.has(id)))).toBe(true);
    expect(
      initialMatches.every(
        (m) => tournamentIds.has(m.tournamentId) && teamIds.has(m.homeId) && teamIds.has(m.awayId),
      ),
    ).toBe(true);
  });

  it("no repite dorsales dentro de un equipo", () => {
    for (const t of initialTeams) {
      const nums = rosterOf(initialPlayers, t.id).map((p) => p.number);
      expect(new Set(nums).size).toBe(nums.length);
    }
  });

  it("reparte entre los jugadores exactamente los goles de los marcadores", () => {
    for (const t of initialTeams) {
      const stats = statsByPlayer(initialMatches, initialEvents);
      const goals = rosterOf(initialPlayers, t.id).reduce(
        (n, p) => n + statsOf(stats, p.id).goals,
        0,
      );
      expect(goals).toBe(teamRecord(initialTeams, initialMatches, t.id).gf);
    }
  });
});

describe("selectores", () => {
  it("resume el panel con datos derivados", () => {
    const s = dashboardSummary(data);
    expect(s.teams).toBe(6);
    expect(s.players).toBe(initialPlayers.length);
    expect(s.activeTournaments).toBe(2);
    expect(s.matchesPlayed).toBe(12);
    expect(s.goals).toBe(weeklyActivity(initialMatches).reduce((n, w) => n + w.goles, 0));
  });

  it("calcula la clasificación y la fecha actual del torneo principal", () => {
    const t = mainTournament(initialTournaments)!;
    expect(t.name).toBe("Apertura 2026");
    expect(currentRound(t, initialMatches)).toBe(5);
    const table = standingsFor(t, initialMatches);
    expect(table).toHaveLength(6);
    expect(table.every((r) => r.pj === 4)).toBe(true);
  });

  it("ordena próximos partidos y resultados por fecha", () => {
    const next = upcomingMatches(initialMatches, 4);
    expect(next.every((m) => m.status === "programado")).toBe(true);
    expect(next[0]!.date <= next[3]!.date).toBe(true);
    const last = recentResults(initialMatches, 3);
    expect(last[0]!.date >= last[2]!.date).toBe(true);
  });

  it("ordena a los goleadores de mayor a menor", () => {
    const top = topScorers(initialPlayers, initialMatches, initialEvents, 4);
    expect(top).toHaveLength(4);
    expect(top[0]!.goals).toBeGreaterThanOrEqual(top[3]!.goals);
  });

  it("elimina un equipo con sus jugadores y partidos y lo retira de los torneos", () => {
    const before = teamAssociations(data, halcones);
    expect(before.players).toBeGreaterThan(0);
    const next = removeTeam(data, halcones);
    expect(next.teams.some((t) => t.id === halcones)).toBe(false);
    expect(teamAssociations(next, halcones)).toEqual({ players: 0, matches: 0, tournaments: [] });
    expect(next.matches).toHaveLength(initialMatches.length - before.matches);
    const kept = new Set(next.matches.map((m) => m.id));
    expect(next.events.every((e) => kept.has(e.matchId))).toBe(true);
  });

  it("los eventos de la semilla reproducen exactamente los marcadores", () => {
    const played = initialMatches.filter((m) => m.status === "finalizado");
    expect(played.map((m) => [m.homeGoals, m.awayGoals])).toEqual(seedScores);
  });

  it("los eventos solo usan jugadores convocados por su equipo", () => {
    for (const e of initialEvents) {
      const m = initialMatches.find((x) => x.id === e.matchId)!;
      const squad = e.teamId === m.homeId ? m.homeSquad : m.awaySquad;
      expect(squad).toContain(e.playerId);
      if (e.assistPlayerId) expect(squad).toContain(e.assistPlayerId);
    }
  });

  it("partidos jugados de un jugador = partidos finalizados en los que fue convocado", () => {
    const stats = statsByPlayer(initialMatches, initialEvents);
    const injured = initialPlayers.find((p) => p.status === "lesionado")!;
    expect(statsOf(stats, injured.id).matches).toBe(2);
    const regular = rosterOf(initialPlayers, injured.teamId)[0]!;
    expect(statsOf(stats, regular.id).matches).toBe(4);
  });

  it("devuelve un registro vacío para un equipo sin partidos", () => {
    expect(teamRecord(initialTeams, [], halcones).pj).toBe(0);
  });
});
