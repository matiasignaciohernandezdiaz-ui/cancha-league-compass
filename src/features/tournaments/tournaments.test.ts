import { describe, expect, it } from "vitest";
import { initialMatches, initialTournaments } from "@/features/league/mock-data";
import { filterTournaments, tournamentStats } from "@/features/league/selectors";
import {
  formatLocked,
  formatRuleError,
  inscriptionError,
  transitionError,
} from "@/features/league/tournament-rules";
import { validateTournament } from "@/features/league/validation";
import type { Match, Tournament } from "@/features/league/types";

const ids = (n: number) => Array.from({ length: n }, (_, i) => `t${i}`);
const base: Tournament = {
  id: "x",
  name: "Prueba",
  description: "",
  seasonId: "s",
  format: "liga",
  startDate: "2026-01-01",
  endDate: "2026-02-01",
  status: "borrador",
  teamIds: ids(4),
};
const match = (over: Partial<Match> = {}): Match => ({
  id: "m",
  tournamentId: "x",
  stage: "liga",
  round: 1,
  homeId: "t0",
  awayId: "t1",
  date: "2026-01-10",
  time: "10:00",
  venue: "",
  status: "programado",
  notes: "",
  homeSquad: [],
  awaySquad: [],
  ...over,
});

describe("reglas de formato", () => {
  it("liga: al menos 2 equipos", () => {
    expect(formatRuleError({ ...base, teamIds: ids(1) })).toBeDefined();
    expect(formatRuleError({ ...base, teamIds: ids(3) })).toBeUndefined();
  });
  it("eliminación directa: potencia de 2", () => {
    expect(formatRuleError({ ...base, format: "eliminacion", teamIds: ids(6) })).toMatch(/hay 6/);
    expect(formatRuleError({ ...base, format: "eliminacion", teamIds: ids(8) })).toBeUndefined();
  });
  it("grupos: equipos suficientes y clasificados potencia de 2", () => {
    const g = { ...base, format: "grupos" as const, groupCount: 2, qualifiersPerGroup: 2 };
    expect(formatRuleError({ ...g, teamIds: ids(3) })).toBeDefined();
    expect(formatRuleError({ ...g, teamIds: ids(8) })).toBeUndefined();
    expect(
      formatRuleError({ ...g, teamIds: ids(9), groupCount: 3, qualifiersPerGroup: 1 }),
    ).toMatch(/clasificados totales/);
  });
  it("valida la configuración de grupos en el formulario", () => {
    const e = validateTournament(
      { ...base, format: "grupos", groupCount: 1, qualifiersPerGroup: 9 },
      [],
    );
    expect(e.groupCount).toBeDefined();
    expect(e.qualifiersPerGroup).toBeDefined();
  });
});

describe("estados", () => {
  it("activar exige cumplir el formato", () => {
    expect(transitionError({ ...base, teamIds: ids(1) }, "en-curso", [])).toBeDefined();
    expect(transitionError(base, "en-curso", [])).toBeUndefined();
  });
  it("no se finaliza con partidos pendientes", () => {
    const t = { ...base, status: "en-curso" as const };
    expect(transitionError(t, "finalizado", [match()])).toMatch(/1 partido/);
    expect(
      transitionError(t, "finalizado", [
        match({ status: "finalizado", homeGoals: 1, awayGoals: 0 }),
      ]),
    ).toBeUndefined();
  });
  it("solo se archiva un torneo finalizado", () => {
    expect(transitionError({ ...base, status: "en-curso" }, "archivado", [])).toBeDefined();
    expect(transitionError({ ...base, status: "finalizado" }, "archivado", [])).toBeUndefined();
  });
});

describe("inscripciones", () => {
  it("se cierran al activar el torneo", () => {
    expect(inscriptionError({ ...base, status: "en-curso" }, "t9", true, [])).toBeDefined();
    expect(inscriptionError(base, "t9", true, [])).toBeUndefined();
  });
  it("no se retira un equipo con partidos en el torneo", () => {
    expect(inscriptionError(base, "t0", false, [match()])).toMatch(/partidos/);
    expect(inscriptionError(base, "t3", false, [match()])).toBeUndefined();
  });
  it("bloquea el formato si hay partidos", () => {
    expect(formatLocked(base, [])).toBe(false);
    expect(formatLocked(base, [match()])).toBe(true);
  });
});

describe("semilla y selectores de torneos", () => {
  it("los torneos activos de la semilla cumplen su formato", () => {
    for (const t of initialTournaments.filter((x) => x.status === "en-curso"))
      expect(formatRuleError(t)).toBeUndefined();
  });
  it("calcula estadísticas solo con partidos reales", () => {
    const apertura = initialTournaments[0]!;
    const s = tournamentStats(initialMatches, apertura.id);
    expect(s.total).toBe(15);
    expect(s.played).toBe(12);
    expect(s.homeWins + s.draws + s.awayWins).toBe(12);
  });
  it("filtra por formato y estado", () => {
    const res = filterTournaments(initialTournaments, {
      q: "",
      seasonId: "todas",
      format: "eliminacion",
      status: "en-curso",
    });
    expect(res.map((t) => t.name)).toEqual(["Copa Vecinal"]);
  });
});
