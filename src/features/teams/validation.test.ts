import { describe, expect, it } from "vitest";
import { validateTeam } from "./validation";
import type { TeamInput, TeamRecord } from "./types";

const base: TeamInput = {
  name: "",
  coach: "",
  description: "",
  color: "#35E66B",
  status: "activo",
};
const existing: TeamRecord[] = [
  { ...base, id: "t1", name: "Halcones FC", short: "HAL", createdAt: "2024-01-01" },
];

describe("validateTeam", () => {
  it("requires a name", () => {
    expect(validateTeam(base, existing).name).toBe("El nombre del equipo es obligatorio.");
  });
  it("rejects duplicate names ignoring case and accents", () => {
    expect(validateTeam({ ...base, name: "  halcónes fc " }, existing).name).toBe(
      "Ya existe un equipo con ese nombre.",
    );
  });
  it("allows keeping the same name when editing that team", () => {
    expect(validateTeam({ ...base, name: "Halcones FC" }, existing, "t1").name).toBeUndefined();
  });
});
