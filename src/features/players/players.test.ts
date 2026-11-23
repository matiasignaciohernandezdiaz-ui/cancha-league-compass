import { describe, expect, it } from "vitest";
import { initialPlayers, initialTeams } from "@/features/league/mock-data";
import { filterPlayers, fullName, type PlayerFilter } from "@/features/league/selectors";
import { ageOn, validatePlayer } from "@/features/league/validation";
import type { Player } from "@/features/league/types";

const all: PlayerFilter = { q: "", teamId: "todos", position: "todas", status: "todos" };

describe("filterPlayers", () => {
  it("sin filtros devuelve todos los jugadores", () => {
    expect(filterPlayers(initialPlayers, all)).toHaveLength(initialPlayers.length);
  });
  it("busca por nombre ignorando mayúsculas y tildes", () => {
    const target = initialPlayers.find((p) => /[áéíóú]/.test(fullName(p)))!;
    const plain = fullName(target)
      .normalize("NFD")
      .replace(/\p{Diacritic}/gu, "")
      .toUpperCase();
    expect(filterPlayers(initialPlayers, { ...all, q: plain }).map((p) => p.id)).toContain(
      target.id,
    );
  });
  it("combina filtros de equipo, posición y estado", () => {
    const teamId = initialTeams[1]!.id;
    const res = filterPlayers(initialPlayers, {
      ...all,
      teamId,
      position: "DEL",
      status: "activo",
    });
    expect(res.length).toBeGreaterThan(0);
    expect(
      res.every((p) => p.teamId === teamId && p.position === "DEL" && p.status === "activo"),
    ).toBe(true);
  });
});

describe("edad y validación de jugadores", () => {
  it("calcula la edad cumplida", () => {
    expect(ageOn("2000-06-15", "2026-06-14")).toBe(25);
    expect(ageOn("2000-06-15", "2026-06-15")).toBe(26);
    expect(Number.isNaN(ageOn("no-es-fecha", "2026-01-01"))).toBe(true);
  });

  const base: Omit<Player, "id"> = {
    firstName: "Ana",
    lastName: "Soto",
    teamId: initialTeams[0]!.id,
    position: "MED",
    number: 98,
    birthDate: "2000-01-01",
    nationality: "Chile",
    status: "activo",
    stats: { matches: 0, goals: 0, assists: 0, yellow: 0, red: 0 },
  };

  it("acepta un jugador válido", () => {
    expect(validatePlayer(base, initialPlayers, undefined, "2026-11-23")).toEqual({});
  });
  it("rechaza fechas de nacimiento imposibles", () => {
    expect(
      validatePlayer({ ...base, birthDate: "2025-01-01" }, [], undefined, "2026-11-23").birthDate,
    ).toBeDefined();
  });
  it("valida el dorsal al cambiar de equipo", () => {
    const rival = initialPlayers.find((p) => p.teamId === initialTeams[1]!.id)!;
    const mover = initialPlayers.find((p) => p.teamId === initialTeams[0]!.id)!;
    const errors = validatePlayer(
      { ...mover, teamId: rival.teamId, number: rival.number },
      initialPlayers,
      mover.id,
    );
    expect(errors.number).toBe("Ese número ya está ocupado en el equipo.");
  });
});
