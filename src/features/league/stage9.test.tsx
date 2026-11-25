import { describe, expect, it } from "vitest";
import { act, renderHook } from "@testing-library/react";
import type { ReactNode } from "react";
import { DATA_VERSION, parseStored, seedData, type LeagueData } from "./persistence";
import { LeagueProvider, useLeague } from "./store";
import { actorOf, can } from "./permissions";
import { notificationsFor } from "./notifications";
import { globalSearch } from "./search";
import { sanctionProgress, type SanctionRecord } from "./discipline-rules";
import { withoutError } from "./validation";
import { initialUserRoles, initialUsers } from "./mock-data";

const byName = (n: string) => initialUsers.find((u) => u.name === n)!;
const admin = byName("Ignacio Torres");
const dele = byName("Carlos Díaz");
const arb = byName("Rodrigo Silva");
const actor = (name?: string) => actorOf(name ? byName(name) : undefined, initialUserRoles);

/** Repositorio en memoria que imita localStorage (para probar guardar/cargar/restablecer). */
function memoryRepo(initial?: string) {
  let raw: string | null = initial ?? null;
  return {
    get raw() {
      return raw;
    },
    load: () => parseStored(raw),
    save: (d: LeagueData) => {
      raw = JSON.stringify({ version: DATA_VERSION, data: d });
    },
    clear: () => {
      raw = null;
    },
  };
}
const render = (repo: ReturnType<typeof memoryRepo>) =>
  renderHook(() => useLeague(), {
    wrapper: ({ children }: { children: ReactNode }) => (
      <LeagueProvider repository={repo}>{children}</LeagueProvider>
    ),
  });

describe("persistencia de demostración", () => {
  it("rechaza datos inválidos o de otra versión sin romper", () => {
    expect(parseStored(null)).toBeUndefined();
    expect(parseStored("{no es json")).toBeUndefined();
    expect(parseStored(JSON.stringify({ version: 0, data: seedData() }))).toBeUndefined();
    expect(
      parseStored(JSON.stringify({ version: DATA_VERSION, data: { ...seedData(), teams: "x" } })),
    ).toBeUndefined();
    expect(parseStored(JSON.stringify({ version: DATA_VERSION, data: seedData() }))).toBeTruthy();
  });

  it("descarta un usuario de sesión que ya no existe", () => {
    const d = parseStored(
      JSON.stringify({ version: DATA_VERSION, data: { ...seedData(), currentUserId: "nadie" } }),
    );
    expect(d?.currentUserId).toBeUndefined();
  });

  it("guarda los cambios y el usuario elegido, y los recupera al recargar", () => {
    const repo = memoryRepo();
    const first = render(repo);
    act(() => void first.result.current.login(dele.id));
    act(() => void first.result.current.markNotificationsRead(["x:1"]));
    expect(repo.raw).toContain(dele.id);
    expect(repo.raw).not.toMatch(/password|token/i);
    const second = render(repo);
    expect(second.result.current.currentUser?.id).toBe(dele.id);
    expect(second.result.current.notificationsRead[dele.id]).toEqual(["x:1"]);
  });

  it("restablecer vuelve a la semilla y borra lo guardado", () => {
    const repo = memoryRepo();
    const { result } = render(repo);
    const team = result.current.teams[0]!.id;
    act(() => void result.current.deleteTeam(team));
    expect(result.current.teams.some((t) => t.id === team)).toBe(false);
    act(() => result.current.resetDemo());
    expect(result.current.teams.some((t) => t.id === team)).toBe(true);
    expect(result.current.currentUser?.id).toBe(admin.id);
  });
});

it("solo el administrador puede restablecer la demostración", () => {
  for (const name of ["Paula Méndez", "Carlos Díaz", "Rodrigo Silva", "Visitante"])
    expect(can(actor(name), "demo.reset")).toBe(false);
  expect(can(actor("Ignacio Torres"), "demo.reset")).toBe(true);
  const { result } = render(memoryRepo());
  act(() => void result.current.login(byName("Paula Méndez").id));
  const team = result.current.teams[0]!.id;
  act(() => void result.current.deleteTeam(team));
  let res: ReturnType<typeof result.current.resetDemo> | undefined;
  act(() => void (res = result.current.resetDemo()));
  expect(res?.ok).toBe(false);
  expect(result.current.teams.some((t) => t.id === team)).toBe(false); // nada se restableció
});

describe("sanciones: historial y edición", () => {
  it("cambiar de equipo no altera el avance de una sanción anterior", () => {
    const d = seedData();
    const s = d.sanctions[0]!; // sanción manual con equipo guardado
    const rec: SanctionRecord = { ...s, kind: "manual" };
    const before = sanctionProgress(rec, d.matches, d.players);
    const moved = d.players.map((p) =>
      p.id === s.playerId ? { ...p, teamId: d.teams.find((t) => t.id !== s.teamId)!.id } : p,
    );
    expect(sanctionProgress(rec, d.matches, moved)).toEqual(before);
  });

  it("editar una sanción conserva su equipo aunque el jugador se haya transferido", () => {
    const { result } = render(memoryRepo());
    const s = result.current.sanctions[0]!;
    const player = result.current.players.find((p) => p.id === s.playerId)!;
    const other = result.current.teams.find((t) => t.id !== s.teamId)!.id;
    act(() => void result.current.savePlayer({ ...player, teamId: other }, player.id));
    let res: ReturnType<typeof result.current.saveSanction> | undefined;
    act(() => void (res = result.current.saveSanction({ ...s, matches: 3 }, s.id)));
    expect(res?.ok).toBe(true);
    expect(result.current.sanctions[0]).toMatchObject({ teamId: s.teamId, matches: 3 });
  });

  it("editar una multa conserva su estado", () => {
    const { result } = render(memoryRepo());
    const f = result.current.fines.find((x) => x.status === "pagada")!;
    act(() => void result.current.saveFine({ ...f, amount: 25000 }, f.id));
    expect(result.current.fines.find((x) => x.id === f.id)).toMatchObject({
      amount: 25000,
      status: "pagada",
    });
  });
});

describe("notificaciones derivadas", () => {
  const d = seedData();
  const today = "2026-11-25";
  const ids = (name?: string) => notificationsFor(actor(name), d, today).map((n) => n.id);

  it("no duplica y cada rol ve lo suyo", () => {
    for (const name of [undefined, "Ignacio Torres", "Carlos Díaz", "Rodrigo Silva"]) {
      const list = ids(name);
      expect(new Set(list).size).toBe(list.length);
    }
    expect(ids().some((i) => i.startsWith("multa:"))).toBe(false); // Público: sin multas
    expect(ids("Ignacio Torres").some((i) => i.startsWith("multa:"))).toBe(true);
    expect(ids("Rodrigo Silva").some((i) => i.startsWith("arbitro:"))).toBe(true);
    expect(ids("Rodrigo Silva").some((i) => i.startsWith("multa:"))).toBe(false);
  });

  it("el delegado solo ve multas y próximos partidos de su equipo", () => {
    const list = notificationsFor(actor("Carlos Díaz"), d, today);
    for (const n of list.filter((x) => x.kind === "proximo")) {
      const m = d.matches.find((x) => x.id === n.matchId)!;
      expect([m.homeId, m.awayId]).toContain(dele.teamId);
    }
    for (const n of list.filter((x) => x.kind === "multa")) {
      const f = d.fines.find((x) => n.id === `multa:${x.id}`)!;
      const team = f.teamId ?? d.players.find((p) => p.id === f.playerId)?.teamId;
      expect(team).toBe(dele.teamId);
    }
  });

  it("el árbitro no recibe 'próximo' duplicado de un partido asignado", () => {
    const list = ids("Rodrigo Silva");
    for (const i of list.filter((x) => x.startsWith("arbitro:")))
      expect(list).not.toContain(i.replace("arbitro:", "proximo:"));
    expect(arb.id).toBeTruthy();
  });
});

describe("búsqueda global", () => {
  const d = seedData();
  it("busca por nombre sin tildes y exige 2 caracteres", () => {
    expect(globalSearch("h", actor(), d)).toEqual([]);
    expect(globalSearch("halcon", actor(), d).some((r) => r.kind === "equipo")).toBe(true);
  });

  it("no muestra torneos en borrador ni sus partidos a Público", () => {
    const draft = {
      ...d.tournaments[0]!,
      id: "draft",
      name: "Copa Secreta",
      status: "borrador" as const,
    };
    const data = { ...d, tournaments: [...d.tournaments, draft] };
    expect(globalSearch("secreta", actor(), data)).toEqual([]);
    expect(globalSearch("secreta", actor("Ignacio Torres"), data)).toHaveLength(1);
  });

  it("no busca por datos privados (fecha de nacimiento)", () => {
    const p = d.players[0]!;
    expect(globalSearch(p.birthDate, actor(), d)).toEqual([]);
  });
});

it("withoutError quita solo el campo corregido", () => {
  expect(withoutError({ a: "x", b: "y" }, "a")).toEqual({ b: "y" });
  const same = { a: "x" };
  expect(withoutError(same, "z")).toBe(same);
});
