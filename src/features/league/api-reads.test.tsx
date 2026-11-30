import { createElement, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, renderHook, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { createHttpClient } from "@/api/http";
import { createSession, CSRF_COOKIE } from "@/api/session";
import { statusMessage } from "@/api/errors";
import { fetchAllPlayers, fetchTeams, fetchTournaments, toPlayer } from "@/api/league-reads";
import { AuthProvider } from "@/features/auth/auth";
import { useAuth } from "@/features/auth/auth-state";
import { useVisibleTournaments } from "@/features/auth/useCan";
import { initialTeams } from "./mock-data";
import { emptyRepository } from "./persistence";
import { useRemoteStatus } from "./remote-status";
import { LeagueProvider, useLeague } from "./store";

const json = (status: number, body?: unknown) =>
  new Response(body === undefined ? null : JSON.stringify(body), { status });

describe("repositorio de lecturas", () => {
  it("recorre todas las páginas de jugadores con el máximo permitido y conserva los filtros", async () => {
    const urls: string[] = [];
    const http = createHttpClient({
      baseUrl: "/api/v1",
      fetchImpl: vi.fn(async (input: string | URL | Request) => {
        const url = new URL(String(input), "https://app.test");
        urls.push(url.pathname + url.search);
        const page = Number(url.searchParams.get("page"));
        const items = Array.from({ length: page < 3 ? 100 : 30 }, (_, i) => ({
          id: `${page}-${i}`,
        }));
        return json(200, { items, page, pageSize: 100, total: 230 });
      }),
    });
    const players = await fetchAllPlayers(http, { teamId: "t1" });
    expect(players).toHaveLength(230);
    expect(urls).toEqual([
      "/api/v1/players?teamId=t1&page=1&pageSize=100",
      "/api/v1/players?teamId=t1&page=2&pageSize=100",
      "/api/v1/players?teamId=t1&page=3&pageSize=100",
    ]);
  });

  it("se detiene ante una página vacía aunque el total diga otra cosa", async () => {
    const fetchImpl = vi.fn(async () => json(200, { items: [], page: 1, pageSize: 100, total: 5 }));
    const http = createHttpClient({ baseUrl: "", fetchImpl });
    expect(await fetchAllPlayers(http)).toEqual([]);
    expect(fetchImpl).toHaveBeenCalledTimes(1);
  });

  it("equipos y torneos sin paginación, con los filtros del backend codificados", async () => {
    const urls: string[] = [];
    const http = createHttpClient({
      baseUrl: "/api/v1",
      fetchImpl: vi.fn(async (input: string | URL | Request) => {
        urls.push(String(input));
        return json(200, []);
      }),
    });
    await fetchTeams(http, { q: "halcón", status: "activo" });
    await fetchTournaments(http, { seasonId: "s1", status: "en-curso" });
    expect(urls).toEqual([
      "/api/v1/teams?q=halc%C3%B3n&status=activo",
      "/api/v1/tournaments?seasonId=s1&status=en-curso",
    ]);
  });

  it("birthDate omitida por el servidor queda vacía en la interfaz", () => {
    expect(
      toPlayer({
        id: "p",
        firstName: "A",
        lastName: "B",
        teamId: "t",
        position: "DEL",
        number: 9,
        nationality: "",
        status: "activo",
      }).birthDate,
    ).toBe("");
  });
});

const TEAM = {
  id: "a1",
  name: "Halcones",
  short: "HAL",
  coach: "",
  description: "",
  color: "#fff",
  status: "activo",
  createdAt: "2026-01-01",
  version: "AQ==",
};
const SEASON = {
  id: "s1",
  name: "2026",
  startDate: "2026-01-01",
  endDate: "2026-12-31",
  status: "en-curso",
  version: "AQ==",
};
const PUBLIC_T = {
  id: "t1",
  name: "Liga",
  description: "",
  seasonId: "s1",
  format: "liga",
  startDate: "2026-01-01",
  endDate: "2026-12-31",
  status: "en-curso",
  teamIds: ["a1"],
  version: "AQ==",
};
const DRAFT_T = { ...PUBLIC_T, id: "t2", name: "Secreto", status: "borrador" };
const PLAYER = {
  id: "p1",
  firstName: "Ana",
  lastName: "Pérez",
  teamId: "a1",
  position: "DEL",
  number: 9,
  nationality: "CL",
  status: "activo",
  version: "AQ==",
};
const org = {
  id: "u1",
  name: "Org",
  email: "org@liga.cl",
  active: true,
  preferences: {},
  roles: ["organizador"],
};

/** Backend simulado que aplica la misma visibilidad que el real según el Bearer. */
function backend(opts: { failTeams?: number } = {}) {
  const calls: string[] = [];
  let failTeams = opts.failTeams ?? 0;
  const fetchImpl = vi.fn(async (input: string | URL | Request, init?: RequestInit) => {
    const url = String(input).replace("/api/v1", "");
    calls.push(url);
    await Promise.resolve();
    const staff = (init?.headers as Record<string, string>)["Authorization"] === "Bearer t";
    if (url === "/auth/refresh") return json(401, { title: "x", status: 401 });
    if (url === "/auth/login") return json(200, { accessToken: "t", expiresIn: 600, user: org });
    if (url.startsWith("/teams")) {
      if (failTeams > 0)
        return (failTeams--, json(500, { title: "Error del servidor.", status: 500 }));
      return json(200, [TEAM]);
    }
    if (url.startsWith("/seasons")) return json(200, [SEASON]);
    if (url.startsWith("/tournaments")) return json(200, staff ? [PUBLIC_T, DRAFT_T] : [PUBLIC_T]);
    if (url.startsWith("/matches"))
      return json(200, { items: [], page: 1, pageSize: 100, total: 0 });
    if (url.startsWith("/players"))
      return json(200, {
        items: [staff ? { ...PLAYER, birthDate: "2000-05-01" } : PLAYER],
        page: 1,
        pageSize: 100,
        total: 1,
      });
    return json(404);
  });
  return { calls, session: createSession({ fetchImpl, cookies: () => `${CSRF_COOKIE}=c` }) };
}

/** Sesión resuelta y datos ya entregados al store. */
const loaded = (c: {
  auth: ReturnType<typeof useAuth>;
  remote: ReturnType<typeof useRemoteStatus>;
}) => c.auth.mode === "api" && c.auth.status === "ready" && c.remote.status === "ready";

function renderApi(api: ReturnType<typeof backend>) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return renderHook(
    () => ({
      league: useLeague(),
      remote: useRemoteStatus(),
      auth: useAuth(),
      visible: useVisibleTournaments(),
    }),
    {
      wrapper: ({ children }: { children: ReactNode }) =>
        createElement(QueryClientProvider, {
          client,
          children: createElement(AuthProvider, {
            mode: "api",
            session: api.session,
            children: createElement(LeagueProvider, { repository: emptyRepository, children }),
          }),
        }),
    },
  );
}

describe("modo api: las pantallas reciben los datos del backend", () => {
  it("visitante: datos públicos, sin borradores ni birthDate, y nunca datos de demostración", async () => {
    const api = backend();
    const { result } = renderApi(api);
    expect(result.current.league.teams).toEqual([]);
    await waitFor(() => expect(loaded(result.current)).toBe(true));
    expect(result.current.league.teams.map((t) => t.name)).toEqual(["Halcones"]);
    expect(result.current.league.teams.some((t) => initialTeams.some((d) => d.id === t.id))).toBe(
      false,
    );
    expect(result.current.league.seasons.map((s) => s.id)).toEqual(["s1"]);
    expect(result.current.league.tournaments.map((t) => t.id)).toEqual(["t1"]);
    expect(result.current.league.players[0]).toMatchObject({ id: "p1", birthDate: "" });
    expect(result.current.league.getTeam("a1")?.crestUrl).toBeUndefined();
  });

  it("al ingresar como organizador se vuelve a leer con su sesión: borradores y birthDate", async () => {
    const api = backend();
    const { result } = renderApi(api);
    await waitFor(() => expect(loaded(result.current)).toBe(true));
    await act(async () => {
      if (result.current.auth.mode === "api") await result.current.auth.login("org@liga.cl", "x");
    });
    await waitFor(() =>
      expect(result.current.league.tournaments.map((t) => t.id)).toEqual(["t1", "t2"]),
    );
    expect(result.current.visible.map((t) => t.id)).toEqual(["t1", "t2"]);
    expect(result.current.league.players[0]!.birthDate).toBe("2000-05-01");
    // Equipos y temporadas no dependen de la sesión: no se vuelven a pedir.
    expect(api.calls.filter((c) => c.startsWith("/teams"))).toHaveLength(1);
    expect(api.calls.filter((c) => c.startsWith("/tournaments"))).toHaveLength(2);
  });

  it("si una lectura falla se informa sin detalles y se puede reintentar", async () => {
    const api = backend({ failTeams: 1 });
    const { result } = renderApi(api);
    await waitFor(() => expect(result.current.remote.status).toBe("error"));
    expect(result.current.remote.error).toBe(statusMessage[500]);
    expect(result.current.league.teams).toEqual([]);
    act(() => result.current.remote.retry());
    await waitFor(() => expect(loaded(result.current)).toBe(true));
    expect(result.current.league.teams).toHaveLength(1);
  });

  it("resultados vacíos dejan listas vacías (las pantallas muestran su estado vacío)", async () => {
    const fetchImpl = vi.fn(async (input: string | URL | Request) => {
      const url = String(input);
      if (url.endsWith("/auth/refresh")) return json(401, { title: "x", status: 401 });
      if (url.includes("/players") || url.includes("/matches"))
        return json(200, { items: [], page: 1, pageSize: 100, total: 0 });
      return json(200, []);
    });
    const { result } = renderApi({
      calls: [],
      session: createSession({ fetchImpl, cookies: () => "" }),
    });
    await waitFor(() => expect(loaded(result.current)).toBe(true));
    expect([
      result.current.league.teams,
      result.current.league.players,
      result.current.league.tournaments,
    ]).toEqual([[], [], []]);
  });
});
