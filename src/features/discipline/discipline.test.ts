import { describe, expect, it } from "vitest";
import {
  initialEvents,
  initialMatches,
  initialPlayers,
  initialTeams,
  initialTournaments,
} from "@/features/league/mock-data";
import {
  autoSanctions,
  sanctionProgress,
  validateFine,
  validateSanction,
  YELLOW_LIMIT,
} from "@/features/league/discipline-rules";
import {
  leaders,
  scopeMatches,
  statsByPlayer,
  statsOf,
  teamPerformance,
  tournamentScorers,
} from "@/features/league/selectors";
import type { Match, MatchEvent } from "@/features/league/types";

const apertura = initialTournaments[0]!;
const copa = initialTournaments[1]!;

describe("estadísticas por alcance", () => {
  it("los goleadores del torneo suman exactamente los goles de sus partidos", () => {
    const own = initialMatches.filter(
      (m) => m.tournamentId === apertura.id && m.status === "finalizado",
    );
    const goals = own.reduce((n, m) => n + m.homeGoals! + m.awayGoals!, 0);
    const all = tournamentScorers(initialPlayers, initialMatches, initialEvents, apertura.id, 999);
    expect(all.reduce((n, x) => n + x.value, 0)).toBe(goals);
    expect(tournamentScorers(initialPlayers, initialMatches, initialEvents, copa.id, 5)).toEqual(
      [],
    );
  });
  it("filtra por torneo y por temporada", () => {
    expect(
      scopeMatches(initialMatches, initialTournaments, {
        tournamentId: copa.id,
        seasonId: "todas",
      }).every((m) => m.tournamentId === copa.id),
    ).toBe(true);
    expect(
      scopeMatches(initialMatches, initialTournaments, {
        tournamentId: "todos",
        seasonId: initialTournaments[2]!.seasonId,
      }),
    ).toEqual([]);
  });
  it("el rendimiento de equipos coincide con la tabla y cuenta tarjetas", () => {
    const perf = teamPerformance(initialTeams, initialMatches, initialEvents);
    const yellows = initialEvents.filter((e) => e.type === "amarilla").length;
    expect(perf.reduce((n, r) => n + r.yellow, 0)).toBe(yellows);
    expect(perf.every((r) => r.pj === 4)).toBe(true);
    const gf = perf.reduce((n, r) => n + r.gf, 0);
    expect(perf.reduce((n, r) => n + r.gc, 0)).toBe(gf);
  });
  it("los rankings solo incluyen valores positivos y ordenados", () => {
    const top = leaders(
      initialPlayers,
      statsByPlayer(initialMatches, initialEvents),
      "assists",
      50,
    );
    expect(top.every((x) => x.value > 0)).toBe(true);
    expect(top[0]!.value).toBeGreaterThanOrEqual(top[top.length - 1]!.value);
  });
});

const m = (id: string, date: string, over: Partial<Match> = {}): Match => ({
  id,
  tournamentId: "tr",
  stage: "liga",
  round: 1,
  homeId: "A",
  awayId: "B",
  date,
  time: "10:00",
  venue: "",
  status: "finalizado",
  homeGoals: 0,
  awayGoals: 0,
  notes: "",
  homeSquad: ["p"],
  awaySquad: [],
  ...over,
});
const card = (matchId: string, type: "amarilla" | "roja", minute = 10): MatchEvent => ({
  id: `${matchId}-${type}-${minute}`,
  matchId,
  type,
  minute,
  teamId: "A",
  playerId: "p",
});

describe("sanciones automáticas", () => {
  it("roja = 1 partido y cada 5 amarillas en un torneo = 1 partido", () => {
    const ms = Array.from({ length: YELLOW_LIMIT }, (_, i) => m(`m${i}`, `2026-01-0${i + 1}`));
    const evs = [...ms.map((x) => card(x.id, "amarilla")), card("m4", "roja", 80)];
    const auto = autoSanctions(ms, evs);
    expect(auto.map((s) => s.reason)).toEqual([
      `${YELLOW_LIMIT} amarillas acumuladas`,
      "Tarjeta roja",
    ]);
    expect(autoSanctions([{ ...ms[0]!, status: "en-vivo" }], [card("m0", "roja")])).toEqual([]);
  });
  it("calcula los partidos cumplidos con los partidos posteriores de su equipo", () => {
    const origin = m("o", "2026-01-01");
    const later = [m("l1", "2026-01-08"), m("l2", "2026-01-15", { status: "programado" })];
    const s = autoSanctions([origin], [card("o", "roja")])[0]!;
    const players = [{ ...initialPlayers[0]!, id: "p", teamId: "A" }];
    expect(sanctionProgress(s, [origin, ...later], players)).toEqual({
      served: 1,
      remaining: 0,
      completed: true,
    });
    expect(sanctionProgress({ ...s, matches: 3 }, [origin, ...later], players).remaining).toBe(2);
  });
});

describe("validaciones de disciplina", () => {
  const p = initialPlayers[0]!;
  it("la sanción manual exige un torneo del equipo del jugador", () => {
    const ctx = { players: initialPlayers, tournaments: initialTournaments };
    const ok = {
      playerId: p.id,
      tournamentId: apertura.id,
      matches: 2,
      reason: "Agresión",
      date: "2026-11-24",
    };
    expect(validateSanction(ok, ctx)).toEqual({});
    expect(validateSanction({ ...ok, matches: 0, reason: "" }, ctx)).toMatchObject({
      matches: expect.any(String),
      reason: expect.any(String),
    });
    const notEnrolled = initialTournaments.find((t) => !t.teamIds.includes(p.teamId));
    if (notEnrolled)
      expect(
        validateSanction({ ...ok, tournamentId: notEnrolled.id }, ctx).tournamentId,
      ).toBeDefined();
  });
  it("la multa va a un jugador o a un equipo, con monto válido", () => {
    const ctx = { players: initialPlayers, teams: initialTeams };
    const base = {
      amount: 15000,
      reason: "Inasistencia",
      date: "2026-11-24",
      status: "pendiente" as const,
    };
    expect(validateFine({ ...base, playerId: p.id }, ctx)).toEqual({});
    expect(validateFine({ ...base, teamId: initialTeams[0]!.id }, ctx)).toEqual({});
    expect(validateFine({ ...base }, ctx).playerId).toBeDefined();
    expect(
      validateFine({ ...base, playerId: p.id, teamId: initialTeams[0]!.id }, ctx).playerId,
    ).toBeDefined();
    expect(validateFine({ ...base, playerId: p.id, amount: 0 }, ctx).amount).toBeDefined();
  });
  it("las estadísticas de un jugador no cambian al filtrar por un torneo donde no jugó", () => {
    const s = statsOf(
      statsByPlayer(
        initialMatches.filter((x) => x.tournamentId === copa.id),
        initialEvents,
      ),
      p.id,
    );
    expect(s).toEqual({ matches: 0, goals: 0, assists: 0, yellow: 0, red: 0 });
  });
});
