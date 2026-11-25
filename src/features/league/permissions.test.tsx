import { describe, expect, it } from "vitest";
import { act, renderHook } from "@testing-library/react";
import type { ReactNode } from "react";
import { actorOf, can, DENIED, visibleTournament, type Action } from "./permissions";
import { activationError, validateUser } from "./user-rules";
import { initialTeams, initialUserRoles, initialUsers } from "./mock-data";
import { LeagueProvider, useLeague } from "./store";
import type { User } from "./types";

const byName = (n: string) => initialUsers.find((u) => u.name === n)!;
const admin = byName("Ignacio Torres");
const orga = byName("Paula Méndez");
const dele = byName("Carlos Díaz");
const arb = byName("Rodrigo Silva");
const pub = byName("Visitante");
const multi = byName("Andrea Vidal");
const inactive = byName("Usuario inactivo");
const actor = (u?: User) => actorOf(u, initialUserRoles);
const own = dele.teamId!;
const other = initialTeams.find((t) => t.id !== own && t.id !== multi.teamId)!.id;

describe("matriz de permisos", () => {
  const all: Action[] = ["users.manage", "competition.manage", "team.delete", "discipline.manage"];

  it("admin puede todo; organizador todo salvo usuarios", () => {
    for (const a of all) expect(can(actor(admin), a)).toBe(true);
    expect(can(actor(orga), "users.manage")).toBe(false);
    expect(can(actor(orga), "competition.manage")).toBe(true);
    expect(can(actor(orga), "match.operate", { match: {} })).toBe(true);
  });

  it("público y sin sesión no pueden nada ni ven borradores", () => {
    for (const u of [pub, undefined]) {
      const ac = actor(u);
      for (const a of [...all, "fines.view", "personal.view", "notes.view"] as Action[])
        expect(can(ac, a, { teamId: own })).toBe(false);
      expect(visibleTournament(ac, { status: "borrador" })).toBe(false);
      expect(visibleTournament(ac, { status: "en-curso" })).toBe(true);
    }
  });

  it("usuario inactivo actúa como Público", () => {
    expect(actor(inactive).roles).toEqual(["publico"]);
    expect(can(actor(inactive), "competition.manage")).toBe(false);
  });

  it("delegado solo sobre su equipo", () => {
    const d = actor(dele);
    expect(can(d, "team.edit", { teamId: own })).toBe(true);
    expect(can(d, "team.edit", { teamId: other })).toBe(false);
    expect(can(d, "team.create")).toBe(false);
    expect(can(d, "team.delete", { teamId: own })).toBe(false);
    expect(can(d, "player.create", { teamId: own })).toBe(true);
    expect(can(d, "player.create", { teamId: other })).toBe(false);
    expect(can(d, "player.edit", { teamId: own, targetTeamId: other })).toBe(false);
    expect(can(d, "fines.view", { teamId: own })).toBe(true);
    expect(can(d, "fines.view", { teamId: other })).toBe(false);
    expect(can(d, "match.squad", { teamId: own, match: {} })).toBe(true);
    expect(can(d, "match.operate", { match: {} })).toBe(false);
    expect(can(d, "competition.manage")).toBe(false);
  });

  it("delegado sin equipo (equipo eliminado) no tiene propiedad", () => {
    const d = actorOf({ ...dele, teamId: undefined }, initialUserRoles);
    expect(can(d, "team.edit", { teamId: own })).toBe(false);
  });

  it("árbitro solo opera partidos asignados", () => {
    const a = actor(arb);
    expect(can(a, "match.operate", { match: { refereeId: arb.id } })).toBe(true);
    expect(can(a, "match.operate", { match: { refereeId: multi.id } })).toBe(false);
    expect(can(a, "match.operate", { match: {} })).toBe(false);
    expect(can(a, "match.schedule")).toBe(false);
    expect(can(a, "notes.view")).toBe(true);
  });

  it("multirol combina permisos y conserva restricciones", () => {
    const m = actor(multi);
    expect(m.roles.sort()).toEqual(["arbitro", "delegado"]);
    expect(can(m, "team.edit", { teamId: multi.teamId })).toBe(true);
    expect(can(m, "team.edit", { teamId: own })).toBe(false);
    expect(can(m, "match.operate", { match: { refereeId: multi.id } })).toBe(true);
    expect(can(m, "match.operate", { match: { refereeId: arb.id } })).toBe(false);
    expect(can(m, "competition.manage")).toBe(false);
  });
});

describe("reglas de usuarios", () => {
  const ctx = { users: initialUsers, userRoles: initialUserRoles, teams: initialTeams };
  const base = {
    name: "Nuevo",
    email: "nuevo@ejemplo.cl",
    active: true,
    roles: ["publico" as const],
  };

  it("valida correo único, delegado con equipo y al menos un rol", () => {
    expect(validateUser(base, ctx)).toEqual({});
    expect(validateUser({ ...base, email: "ADMIN@ejemplo.cl" }, ctx).email).toBeTruthy();
    expect(validateUser({ ...base, email: "malo" }, ctx).email).toBeTruthy();
    expect(validateUser({ ...base, roles: [] }, ctx).roles).toBeTruthy();
    expect(validateUser({ ...base, roles: ["delegado"] }, ctx).teamId).toBeTruthy();
  });

  it("no permite quedar sin administrador activo", () => {
    expect(activationError(admin.id, false, initialUsers, initialUserRoles)).toBeTruthy();
    expect(activationError(orga.id, false, initialUsers, initialUserRoles)).toBeUndefined();
    const edit = { ...base, name: admin.name, email: admin.email, roles: ["organizador" as const] };
    expect(validateUser(edit, ctx, admin.id).roles).toBeTruthy();
  });
});

describe("el store rechaza operaciones no autorizadas", () => {
  // Repositorio vacío: cada prueba parte de la semilla, sin depender de localStorage.
  const memory = { load: () => undefined, save: () => {}, clear: () => {} };
  const wrapper = ({ children }: { children: ReactNode }) => (
    <LeagueProvider repository={memory}>{children}</LeagueProvider>
  );
  const setup = () => renderHook(() => useLeague(), { wrapper });

  it("público no puede borrar equipos ni gestionar usuarios", () => {
    const { result } = setup();
    act(() => void result.current.login(pub.id));
    let r: ReturnType<typeof result.current.deleteTeam> | undefined;
    act(() => void (r = result.current.deleteTeam(own)));
    expect(r).toEqual({ ok: false, error: DENIED });
    expect(result.current.teams.some((t) => t.id === own)).toBe(true);
    let u: ReturnType<typeof result.current.setUserActive> | undefined;
    act(() => void (u = result.current.setUserActive(orga.id, false)));
    expect(u).toEqual({ ok: false, error: DENIED });
  });

  it("no se puede ingresar con un usuario inactivo", () => {
    const { result } = setup();
    let r: ReturnType<typeof result.current.login> | undefined;
    act(() => void (r = result.current.login(inactive.id)));
    expect(r?.ok).toBe(false);
  });

  it("el árbitro solo opera su partido asignado", () => {
    const { result } = setup();
    act(() => void result.current.login(arb.id));
    const mine = result.current.matches.find(
      (m) => m.refereeId === arb.id && m.status === "programado",
    )!;
    const notMine = result.current.matches.find(
      (m) => m.refereeId !== arb.id && m.status === "programado",
    )!;
    let a: { ok: boolean } | undefined;
    act(() => void (a = result.current.setMatchNotes(notMine.id, "Clima ok")));
    expect(a).toEqual({ ok: false, error: DENIED });
    act(() => void (a = result.current.setMatchNotes(mine.id, "Clima ok")));
    expect(a?.ok).toBe(true);
  });

  it("borrar un equipo deja a su delegado sin asignar", () => {
    const { result } = setup();
    act(() => void result.current.deleteTeam(own));
    expect(result.current.users.find((u) => u.id === dele.id)?.teamId).toBeUndefined();
  });

  it("solo se asignan árbitros válidos", () => {
    const { result } = setup();
    expect(result.current.referees.map((u) => u.id).sort()).toEqual([arb.id, multi.id].sort());
  });

  it("desactivarse a sí mismo cierra la sesión", () => {
    const { result } = setup();
    act(() => void result.current.login(admin.id));
    act(
      () =>
        void result.current.saveUser({
          name: "Otro admin",
          email: "otro@ejemplo.cl",
          active: true,
          roles: ["admin"],
        }),
    );
    act(() => void result.current.setUserActive(admin.id, false));
    expect(result.current.currentUser).toBeUndefined();
  });
});
