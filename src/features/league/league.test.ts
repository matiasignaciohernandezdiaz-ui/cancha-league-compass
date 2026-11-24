import { describe, expect, it } from "vitest";
import { computeStandings } from "@/features/standings/compute";
import { validateMatch, validatePlayer, validateTournament } from "./validation";
import type { Match, Player, Tournament } from "./types";

const m = (h: string, a: string, hg: number, ag: number): Match => ({
  id: h + a,
  tournamentId: "x",
  stage: "liga",
  round: 1,
  homeId: h,
  awayId: a,
  date: "2026-01-01",
  time: "10:00",
  venue: "",
  status: "finalizado",
  homeGoals: hg,
  awayGoals: ag,
  notes: "",
  homeSquad: [],
  awaySquad: [],
});

describe("computeStandings", () => {
  it("gives 3 points for a win and 1 for a draw", () => {
    const rows = computeStandings(["a", "b", "c"], [m("a", "b", 2, 0), m("b", "c", 1, 1)]);
    expect(rows.find((r) => r.teamId === "a")?.pts).toBe(3);
    expect(rows.find((r) => r.teamId === "b")?.pts).toBe(1);
    expect(rows.find((r) => r.teamId === "c")?.pts).toBe(1);
  });
  it("breaks ties by goal difference", () => {
    const rows = computeStandings(["a", "b", "c"], [m("a", "c", 4, 0), m("b", "c", 1, 0)]);
    expect(rows[0]?.teamId).toBe("a");
  });
  it("ignores matches that are not finished", () => {
    const rows = computeStandings(["a", "b"], [{ ...m("a", "b", 3, 0), status: "programado" }]);
    expect(rows[0]?.pj).toBe(0);
  });
});

const player: Omit<Player, "id"> = {
  firstName: "A",
  lastName: "B",
  teamId: "t1",
  position: "DEL",
  number: 9,
  birthDate: "",
  nationality: "",
  status: "activo",
};

const tournament: Tournament = {
  id: "x",
  name: "T",
  description: "",
  seasonId: "s",
  format: "liga",
  startDate: "2026-01-01",
  endDate: "2026-02-01",
  status: "en-curso",
  teamIds: ["a", "b", "c"],
};

describe("validations", () => {
  it("rejects a shirt number already used in the same team", () => {
    expect(validatePlayer(player, [{ ...player, id: "p1" }]).number).toBe(
      "Ese número ya está ocupado en el equipo.",
    );
  });
  it("allows the same number in a different team", () => {
    expect(validatePlayer(player, [{ ...player, id: "p1", teamId: "t2" }]).number).toBeUndefined();
  });
  it("rejects a match between the same team", () => {
    expect(validateMatch({ ...m("a", "a", 0, 0) }, tournament).awayId).toBe(
      "Local y visitante deben ser equipos distintos.",
    );
  });
  it("rejects a duplicated league pairing (in any order)", () => {
    const existing = [{ ...m("a", "b", 0, 0), status: "programado" as const }];
    expect(validateMatch(m("b", "a", 0, 0), tournament, existing).awayId).toMatch(/ya está/);
  });
  it("rejects matches outside the tournament dates or in a tournament not running", () => {
    expect(
      validateMatch({ ...m("a", "b", 0, 0), date: "2026-03-01" }, tournament).date,
    ).toBeDefined();
    expect(
      validateMatch(m("a", "b", 0, 0), { ...tournament, status: "inscripciones" }).tournamentId,
    ).toBeDefined();
  });
  it("rejects a tournament that ends before it starts", () => {
    expect(
      validateTournament(
        {
          name: "T",
          description: "",
          seasonId: "s",
          format: "liga",
          startDate: "2026-05-01",
          endDate: "2026-04-01",
          status: "borrador",
          teamIds: [],
        },
        [],
      ).endDate,
    ).toBe("La fecha de término debe ser posterior al inicio.");
  });
});
