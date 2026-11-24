import { describe, expect, it } from "vitest";
import {
  autoGroups,
  championOf,
  generateNextRound,
  generateSchedule,
  groupsError,
  roundRobin,
} from "@/features/league/fixtures";
import {
  eventErrors,
  matchTransitionError,
  scoreFromEvents,
  squadError,
  winnerOf,
  withSyncedScore,
} from "@/features/league/match-rules";
import { statsByPlayer, statsOf } from "@/features/league/selectors";
import type { Match, MatchEvent, Player, Tournament } from "@/features/league/types";

const ids = (n: number) => Array.from({ length: n }, (_, i) => `t${i}`);
const T = (over: Partial<Tournament> = {}): Tournament => ({
  id: "tr",
  name: "Test",
  description: "",
  seasonId: "s",
  format: "liga",
  startDate: "2026-01-01",
  endDate: "2026-12-31",
  status: "en-curso",
  teamIds: ids(4),
  ...over,
});
const squad = (team: string) => Array.from({ length: 8 }, (_, i) => `${team}-p${i}`);
const M = (over: Partial<Match> = {}): Match => ({
  id: "m1",
  tournamentId: "tr",
  stage: "liga",
  round: 1,
  homeId: "t0",
  awayId: "t1",
  date: "2026-01-10",
  time: "16:00",
  venue: "",
  status: "en-vivo",
  notes: "",
  homeSquad: squad("t0"),
  awaySquad: squad("t1"),
  ...over,
});
const goal = (
  teamId: string,
  playerId: string,
  minute = 10,
  over: Partial<MatchEvent> = {},
): MatchEvent => ({
  id: `${playerId}-${minute}`,
  matchId: "m1",
  type: "gol",
  minute,
  teamId,
  playerId,
  ...over,
});
/** Finaliza un partido con el marcador indicado (eventos de gol). */
const finish = (m: Match, hg: number, ag: number, over: Partial<Match> = {}) => {
  const evs = [
    ...Array.from({ length: hg }, (_, i) =>
      goal(m.homeId, `${m.homeId}-p1`, i + 1, { matchId: m.id, id: `${m.id}h${i}` }),
    ),
    ...Array.from({ length: ag }, (_, i) =>
      goal(m.awayId, `${m.awayId}-p1`, i + 50, { matchId: m.id, id: `${m.id}a${i}` }),
    ),
  ];
  return withSyncedScore({ ...m, status: "finalizado", ...over }, evs);
};

describe("calendario de liga", () => {
  it("todos contra todos sin duplicados y con localías equilibradas", () => {
    const rounds = roundRobin(ids(6));
    expect(rounds).toHaveLength(5);
    const pairs = rounds.flat().map(([h, a]) => [h, a].sort().join("-"));
    expect(new Set(pairs).size).toBe(15);
    for (const id of ids(6)) {
      const home = rounds.flat().filter(([h]) => h === id).length;
      expect(Math.abs(home - (5 - home))).toBeLessThanOrEqual(1);
    }
    for (const r of rounds) expect(new Set(r.flat()).size).toBe(6); // nadie juega dos veces por fecha
  });
  it("con número impar de equipos, uno descansa cada fecha", () => {
    const rounds = roundRobin(ids(5));
    expect(rounds).toHaveLength(5);
    expect(rounds.every((r) => r.length === 2)).toBe(true);
  });
  it("genera partidos programados, sin resultado, una fecha por semana", () => {
    const res = generateSchedule(T(), []);
    expect(res.ok).toBe(true);
    if (!res.ok) return;
    expect(res.matches).toHaveLength(6);
    expect(res.matches.every((m) => m.status === "programado" && m.homeGoals === undefined)).toBe(
      true,
    );
    expect(res.matches.find((m) => m.round === 2)!.date).toBe("2026-01-08");
  });
  it("no genera si el torneo no está en curso o no cabe en sus fechas", () => {
    expect(generateSchedule(T({ status: "inscripciones" }), []).ok).toBe(false);
    expect(generateSchedule(T({ endDate: "2026-01-05" }), []).ok).toBe(false);
  });
});

describe("eliminación directa", () => {
  const t = T({ format: "eliminacion", teamIds: ids(4) });
  it("cruza 1.º contra último y avanza a los ganadores hasta la final", () => {
    const first = generateSchedule(t, []);
    if (!first.ok) throw new Error(first.error);
    expect(first.matches.map((m) => [m.homeId, m.awayId])).toEqual([
      ["t0", "t3"],
      ["t1", "t2"],
    ]);
    const r1 = first.matches.map((m, i) => ({ ...m, id: `r1-${i}` }));
    expect(generateNextRound(t, r1).ok).toBe(false); // ronda sin terminar
    const played = [finish(r1[0]!, 2, 1), finish(r1[1]!, 0, 3)];
    const final = generateNextRound(t, played);
    if (!final.ok) throw new Error(final.error);
    expect(final.matches).toHaveLength(1);
    expect([final.matches[0]!.homeId, final.matches[0]!.awayId]).toEqual(["t0", "t2"]);
    const champion = finish({ ...final.matches[0]!, id: "f" }, 1, 1, {
      homePenalties: 4,
      awayPenalties: 2,
    });
    expect(championOf(t, [...played, champion])).toBe("t0");
  });
  it("un empate eliminatorio exige penales para finalizar", () => {
    const m = M({ stage: "eliminatoria", homeGoals: 1, awayGoals: 1 });
    const ctx = { tournament: T({ format: "eliminacion" }), matches: [m], today: "2026-02-01" };
    expect(matchTransitionError(m, "finalizado", ctx)).toMatch(/penales/);
    expect(
      matchTransitionError({ ...m, homePenalties: 5, awayPenalties: 4 }, "finalizado", ctx),
    ).toBeUndefined();
    expect(winnerOf({ ...m, status: "finalizado", homePenalties: 5, awayPenalties: 4 })).toBe("t0");
  });
});

describe("grupos + eliminatoria", () => {
  const t = T({ format: "grupos", teamIds: ids(8), groupCount: 2, qualifiersPerGroup: 2 });
  it("reparte en serpentina y valida los grupos", () => {
    const groups = autoGroups(t.teamIds, 2);
    expect(groups.map((g) => g.length)).toEqual([4, 4]);
    expect(groupsError(t, groups)).toBeUndefined();
    expect(groupsError(t, [ids(8), []])).toBeDefined();
  });
  it("genera la fase de grupos y luego los cruces (1.º A vs 2.º B)", () => {
    const tg = {
      ...t,
      groups: [
        ["t0", "t1", "t2", "t3"],
        ["t4", "t5", "t6", "t7"],
      ],
    };
    const gen = generateSchedule(tg, []);
    if (!gen.ok) throw new Error(gen.error);
    expect(gen.matches).toHaveLength(12);
    expect(gen.matches.every((m) => m.stage === "grupo")).toBe(true);
    // Ganan siempre los de número menor → A: t0, t1 · B: t4, t5
    const played = gen.matches.map((m, i) => {
      const homeWins = Number(m.homeId.slice(1)) < Number(m.awayId.slice(1));
      return finish({ ...m, id: `g${i}` }, homeWins ? 1 : 0, homeWins ? 0 : 1);
    });
    const ko = generateNextRound(tg, played);
    if (!ko.ok) throw new Error(ko.error);
    expect(ko.matches.map((m) => [m.homeId, m.awayId])).toEqual([
      ["t0", "t5"],
      ["t4", "t1"],
    ]);
  });
});

describe("eventos, convocatoria y estados", () => {
  it("el marcador sale de los eventos y el autogol suma al rival", () => {
    const m = M();
    const evs = [goal("t0", "t0-p1"), goal("t1", "t1-p2", 20, { type: "autogol", id: "ag" })];
    expect(scoreFromEvents(m, evs)).toEqual({ home: 2, away: 0 });
  });
  it("rechaza jugadores no convocados o de otro equipo", () => {
    const m = M();
    expect(
      eventErrors(m, { type: "gol", minute: 5, teamId: "t0", playerId: "t1-p1" }, []).playerId,
    ).toBeDefined();
    expect(eventErrors(m, { type: "gol", minute: 5, teamId: "t0", playerId: "t0-p1" }, [])).toEqual(
      {},
    );
  });
  it("valida minuto, asistencia, expulsión y sustituciones", () => {
    const m = M();
    const red: MatchEvent = {
      id: "r",
      matchId: "m1",
      type: "roja",
      minute: 30,
      teamId: "t0",
      playerId: "t0-p2",
    };
    expect(
      eventErrors(m, { type: "gol", minute: 0, teamId: "t0", playerId: "t0-p1" }, []).minute,
    ).toBeDefined();
    expect(
      eventErrors(
        m,
        { type: "gol", minute: 5, teamId: "t0", playerId: "t0-p1", assistPlayerId: "t0-p1" },
        [],
      ).assistPlayerId,
    ).toBeDefined();
    expect(
      eventErrors(m, { type: "gol", minute: 40, teamId: "t0", playerId: "t0-p2" }, [red]).playerId,
    ).toMatch(/expulsado/);
    expect(
      eventErrors(m, { type: "sustitucion", minute: 60, teamId: "t0", playerId: "t0-p3" }, [])
        .playerInId,
    ).toBeDefined();
  });
  it("no admite eventos si el partido no está en juego", () => {
    expect(
      eventErrors(
        M({ status: "programado" }),
        { type: "gol", minute: 5, teamId: "t0", playerId: "t0-p1" },
        [],
      ).type,
    ).toBeDefined();
  });
  it("la convocatoria solo admite jugadores del propio equipo y no suspendidos", () => {
    const players: Player[] = [
      {
        id: "a",
        firstName: "A",
        lastName: "A",
        teamId: "t0",
        position: "DEL",
        number: 9,
        birthDate: "",
        nationality: "",
        status: "activo",
      },
      {
        id: "b",
        firstName: "B",
        lastName: "B",
        teamId: "t1",
        position: "DEL",
        number: 9,
        birthDate: "",
        nationality: "",
        status: "activo",
      },
      {
        id: "c",
        firstName: "C",
        lastName: "C",
        teamId: "t0",
        position: "DEL",
        number: 8,
        birthDate: "",
        nationality: "",
        status: "suspendido",
      },
    ];
    const m = M({ homeSquad: [] });
    expect(squadError(m, "home", ["a"], players, [])).toBeUndefined();
    expect(squadError(m, "home", ["b"], players, [])).toMatch(/propio equipo/);
    expect(squadError(m, "home", ["c"], players, [])).toMatch(/suspendido/);
  });
  it("no se inicia ni finaliza sin convocados suficientes, torneo en curso o en fecha futura", () => {
    const ctx = { tournament: T(), matches: [], today: "2026-02-01" };
    const prog = M({ status: "programado" });
    expect(matchTransitionError(prog, "en-vivo", ctx)).toBeUndefined();
    expect(matchTransitionError({ ...prog, homeSquad: ["x"] }, "en-vivo", ctx)).toMatch(
      /convocados/,
    );
    expect(matchTransitionError({ ...prog, date: "2026-03-01" }, "en-vivo", ctx)).toMatch(/futura/);
    expect(
      matchTransitionError(prog, "en-vivo", { ...ctx, tournament: T({ status: "finalizado" }) }),
    ).toBeDefined();
    expect(matchTransitionError(prog, "finalizado", ctx)).toMatch(/no está permitido/);
  });
  it("las estadísticas individuales salen de convocatorias y eventos de partidos finalizados", () => {
    const m = finish(M(), 2, 0);
    const evs = [goal("t0", "t0-p1", 10, { assistPlayerId: "t0-p2" }), goal("t0", "t0-p1", 20)];
    const live = M({ id: "m2" });
    const s = statsByPlayer(
      [withSyncedScore(m, evs), live],
      [...evs, goal("t0", "t0-p1", 5, { matchId: "m2", id: "x" })],
    );
    expect(statsOf(s, "t0-p1")).toEqual({ matches: 1, goals: 2, assists: 0, yellow: 0, red: 0 });
    expect(statsOf(s, "t0-p2").assists).toBe(1);
    expect(statsOf(s, "t1-p0").matches).toBe(1);
  });
});
