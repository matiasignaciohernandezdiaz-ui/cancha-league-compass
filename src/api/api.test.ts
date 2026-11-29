import { describe, expect, it, vi } from "vitest";
import { readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { renderHook } from "@testing-library/react";
import { createElement, type ReactNode } from "react";
import { actorOf, allRoles, can, type Action } from "@/features/league/permissions";
import { initialTeams, initialUserRoles, initialUsers } from "@/features/league/mock-data";
import { LeagueProvider, useLeague } from "@/features/league/store";
import type { User } from "@/features/league/types";
import { AUTHORIZATION_MATRIX } from "./authorization";
import { ENDPOINTS } from "./endpoints";
import { ApiError, toFieldErrors } from "./errors";
import { buildPath, buildQuery, createHttpClient } from "./http";
import { readApiConfig } from "./config";
import { createLeagueRepository } from "./index";
import { localRepository } from "@/features/league/persistence";
import { BEGIN, END, renderContractTables } from "./contract-doc";

const DOC = resolve(process.cwd(), "docs/api/CONTRATO-API.md");

describe("matriz de autorización = permissions.ts", () => {
  const delegado = initialUsers.find((u) => u.name === "Carlos Díaz")!;
  const arbitro = initialUsers.find((u) => u.name === "Rodrigo Silva")!;
  const userFor: Record<string, User | undefined> = {
    admin: initialUsers.find((u) => u.name === "Ignacio Torres"),
    organizador: initialUsers.find((u) => u.name === "Paula Méndez"),
    delegado,
    arbitro,
    publico: undefined,
  };
  const other = initialTeams.find((t) => t.id !== delegado.teamId)!.id;

  it("coincide en cada acción y rol, con y sin propiedad", () => {
    for (const role of allRoles) {
      const user = userFor[role];
      const actor = user ? { user, roles: [role] } : actorOf(undefined, initialUserRoles);
      for (const [action, row] of Object.entries(AUTHORIZATION_MATRIX)) {
        const a = action as Action;
        const own = can(actor, a, {
          teamId: delegado.teamId,
          targetTeamId: delegado.teamId,
          match: { refereeId: arbitro.id },
        });
        const foreign = can(actor, a, { teamId: other, targetTeamId: other, match: {} });
        const grant = row[role];
        expect([a, role, own], `${a}/${role}`).toEqual([a, role, grant !== "no"]);
        expect([a, role, foreign], `${a}/${role}`).toEqual([a, role, grant === "si"]);
      }
    }
  });
});

describe("catálogo de endpoints", () => {
  it("no repite método+ruta y cada acción del store existe", () => {
    const keys = ENDPOINTS.map((e) => `${e.method} ${e.path}`);
    expect(new Set(keys).size).toBe(keys.length);
    const memory = { load: () => undefined, save: () => {}, clear: () => {} };
    const { result } = renderHook(() => useLeague(), {
      wrapper: ({ children }: { children: ReactNode }) =>
        createElement(LeagueProvider, { repository: memory, children }),
    });
    const store = result.current as unknown as Record<string, unknown>;
    for (const e of ENDPOINTS.filter((x) => x.storeAction))
      expect(typeof store[e.storeAction!], e.storeAction).toBe("function");
  });

  it("todos los permisos citados existen en la matriz", () => {
    for (const e of ENDPOINTS)
      if (e.permission !== "public" && e.permission !== "session")
        expect(AUTHORIZATION_MATRIX[e.permission]).toBeTruthy();
  });

  it("el documento del contrato está sincronizado con el código", () => {
    const doc = readFileSync(DOC, "utf8");
    const generated = renderContractTables();
    if (process.env["WRITE_CONTRACT"] === "1") {
      const start = doc.indexOf(BEGIN);
      const end = doc.indexOf(END) + END.length;
      writeFileSync(DOC, doc.slice(0, start) + generated + doc.slice(end));
      return;
    }
    expect(doc.replace(/\r\n/g, "\n")).toContain(generated);
  });
});

describe("cliente HTTP y errores", () => {
  it("construye rutas y consultas codificadas", () => {
    expect(buildPath("/teams/:teamId", { teamId: "a b" })).toBe("/teams/a%20b");
    expect(() => buildPath("/teams/:teamId")).toThrow();
    expect(buildQuery({ q: "halcón", page: 2, x: undefined })).toBe("?q=halc%C3%B3n&page=2");
  });

  it("convierte ProblemDetails en ApiError y errores de campo", async () => {
    const fetchImpl = vi.fn(
      async (_url: string | URL | Request, _init?: RequestInit) =>
        new Response(
          JSON.stringify({ title: "Validación", status: 400, errors: { Name: ["Obligatorio"] } }),
          { status: 400 },
        ),
    );
    const http = createHttpClient({ baseUrl: "https://x", fetchImpl, getAccessToken: () => "t" });
    const err = await http.request("POST", "/teams", { body: {} }).catch((e: unknown) => e);
    expect(err).toBeInstanceOf(ApiError);
    expect((err as ApiError).isValidation).toBe(true);
    expect(toFieldErrors<{ name: string }>((err as ApiError).problem)).toEqual({
      name: "Obligatorio",
    });
    const init = fetchImpl.mock.calls[0]![1] as RequestInit;
    expect((init.headers as Record<string, string>)["Authorization"]).toBe("Bearer t");
    expect(init.credentials).toBe("include");
  });

  it("reintenta una vez tras renovar la sesión en un 401", async () => {
    let n = 0;
    const fetchImpl = vi.fn(async () =>
      ++n === 1 ? new Response("", { status: 401 }) : new Response('{"ok":1}', { status: 200 }),
    );
    const http = createHttpClient({ baseUrl: "", fetchImpl, onUnauthorized: async () => true });
    await expect(http.request("GET", "/auth/me")).resolves.toEqual({ ok: 1 });
    expect(fetchImpl).toHaveBeenCalledTimes(2);
  });
});

describe("fuente de datos", () => {
  it("demo por defecto; en api la liga parte vacía y no se guarda en el navegador", () => {
    expect(readApiConfig({}).dataSource).toBe("demo");
    expect(readApiConfig({ VITE_DATA_SOURCE: "api", VITE_API_URL: "https://h/" })).toEqual({
      dataSource: "api",
      baseUrl: "https://h",
    });
    expect(createLeagueRepository({ dataSource: "demo", baseUrl: "" })).toBe(localRepository);
    const api = createLeagueRepository({ dataSource: "api", baseUrl: "" });
    const data = api.load()!;
    expect([data.teams, data.players, data.users, data.matches]).toEqual([[], [], [], []]);
    const setItem = vi.spyOn(Storage.prototype, "setItem");
    api.save(data);
    expect(setItem).not.toHaveBeenCalled();
    setItem.mockRestore();
  });
});
