import { createElement, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, renderHook, waitFor } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { createSession, CSRF_COOKIE } from "@/api/session";
import { statusMessage } from "@/api/errors";
import { AuthProvider } from "@/features/auth/auth";
import { useAuth } from "@/features/auth/auth-state";
import { localRepository, emptyRepository } from "./persistence";
import { dashboardSummary } from "./selectors";
import {
  useDashboardSummary,
  useNotifications,
  useSanctionRecords,
  useStandings,
  useStatsData,
  useVisibleFines,
} from "./server-data";
import { LeagueProvider, useLeague } from "./store";
import type { Tournament } from "./types";

const json = (status: number, body?: unknown) =>
  new Response(body === undefined ? null : JSON.stringify(body), { status });

const LIGA = {
  id: "t1",
  name: "Liga",
  description: "",
  seasonId: "s1",
  format: "liga",
  startDate: "2026-01-01",
  endDate: "2026-12-31",
  status: "en-curso",
  teamIds: ["a", "b"],
} as Tournament;
const row = (teamId: string, won: number, lost: number, gf: number, gc: number) => ({
  teamId,
  played: won + lost,
  won,
  drawn: 0,
  lost,
  goalsFor: gf,
  goalsAgainst: gc,
  points: won * 3,
});
const org = {
  id: "u1",
  name: "Org",
  email: "org@liga.cl",
  active: true,
  preferences: {},
  roles: ["organizador"],
};

/** Backend simulado: registra cada petición y responde según el Bearer. */
function backend(opts: { failDashboard?: number; signedIn?: boolean } = {}) {
  const calls: { method: string; url: string; body?: unknown }[] = [];
  let failDashboard = opts.failDashboard ?? 0;
  const read = new Set<string>();
  const fetchImpl = vi.fn(async (input: string | URL | Request, init?: RequestInit) => {
    const url = String(input).replace("/api/v1", "");
    const method = init?.method ?? "GET";
    const body = init?.body ? JSON.parse(String(init.body)) : undefined;
    calls.push({ method, url, body });
    await Promise.resolve();
    const staff = (init?.headers as Record<string, string>)["Authorization"] === "Bearer t";
    if (url === "/auth/refresh")
      return opts.signedIn
        ? json(200, { accessToken: "t", expiresIn: 600, user: org })
        : json(401, { title: "x", status: 401 });
    if (url === "/auth/login") return json(200, { accessToken: "t", expiresIn: 600, user: org });
    if (url === "/auth/me") return json(200, org);
    if (/^\/(teams|seasons|tournaments)(\?|$)/.test(url)) return json(200, []);
    if (url.startsWith("/players"))
      return json(200, { items: [], page: 1, pageSize: 100, total: 0 });
    if (url === "/tournaments/t1/standings")
      return json(200, { rows: [row("b", 2, 0, 5, 1), row("a", 0, 2, 1, 5)] });
    if (url.startsWith("/stats/teams"))
      return json(200, [
        { ...row("a", 1, 1, 3, 2), yellow: 2, red: 0, cleanSheets: 1, winRate: 50 },
        { ...row("b", 1, 1, 2, 3), yellow: 1, red: 1, cleanSheets: 0, winRate: 50 },
      ]);
    if (url.startsWith("/stats/players"))
      return json(200, [{ playerId: "p1", matches: 2, goals: 3, assists: 1, yellow: 1, red: 0 }]);
    if (url === "/dashboard/summary") {
      if (failDashboard > 0)
        return (failDashboard--, json(503, { title: "Servicio no disponible.", status: 503 }));
      return json(200, {
        teams: 2,
        activeTeams: 2,
        players: 30,
        activeTournaments: 1,
        activeTournamentNames: ["Liga"],
        matchesPlayed: 4,
        goals: 9,
      });
    }
    if (url.startsWith("/sanctions"))
      return json(200, {
        items: [
          {
            id: "auto-roja-e1",
            kind: "automatica",
            playerId: "p1",
            teamId: "a",
            tournamentId: "t1",
            matches: 1,
            reason: "Tarjeta roja",
            date: "2026-03-01",
            served: 1,
            remaining: 0,
            completed: true,
          },
        ],
        page: 1,
        pageSize: 100,
        total: 1,
      });
    if (url.startsWith("/fines"))
      return staff
        ? json(200, { items: [{ id: "f1" }], page: 1, pageSize: 100, total: 1 })
        : json(401, { title: "x", status: 401 });
    if (url === "/me/notifications")
      return json(200, [
        {
          id: "proximo:m1",
          kind: "proximo",
          title: "Próximo partido",
          description: "A vs B",
          date: "2026-03-02",
          matchId: "m1",
          read: read.has("proximo:m1"),
        },
        {
          id: "multa:f1",
          kind: "multa",
          title: "Multa pendiente",
          description: "—",
          date: "2026-03-01",
          read: read.has("multa:f1"),
        },
      ]);
    if (url === "/me/notifications/read" && staff) {
      for (const id of body.ids) read.add(id);
      return json(204);
    }
    return json(404);
  });
  return { calls, session: createSession({ fetchImpl, cookies: () => `${CSRF_COOKIE}=c` }) };
}

function renderApi<T>(api: ReturnType<typeof backend>, hook: () => T) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return renderHook(() => ({ value: hook(), auth: useAuth() }), {
    wrapper: ({ children }: { children: ReactNode }) =>
      createElement(QueryClientProvider, {
        client,
        children: createElement(AuthProvider, {
          mode: "api",
          session: api.session,
          children: createElement(LeagueProvider, { repository: emptyRepository, children }),
        }),
      }),
  });
}

const ALL = { tournamentId: "todos", seasonId: "todas" } as const;
const gets = (api: ReturnType<typeof backend>, prefix: string) =>
  api.calls.filter((c) => c.method === "GET" && c.url.startsWith(prefix));

describe("modo api: datos calculados por el servidor", () => {
  it("la clasificación usa las filas del servidor sin recalcular", async () => {
    const api = backend();
    const { result } = renderApi(api, () => useStandings(LIGA));
    await waitFor(() => expect(result.current.value.rows).toHaveLength(2));
    expect(result.current.value.rows[0]).toMatchObject({
      teamId: "b",
      pj: 2,
      g: 2,
      gf: 5,
      gc: 1,
      dg: 4,
      pts: 6,
      form: [],
    });
    expect(result.current.value.loading).toBe(false);
  });

  it("estadísticas con el alcance como filtro y totales a partir de las filas", async () => {
    const api = backend();
    const { result } = renderApi(api, () =>
      useStatsData({ tournamentId: "t1", seasonId: "todas" }),
    );
    await waitFor(() => expect(result.current.value.teams).toHaveLength(2));
    expect(gets(api, "/stats/teams").map((c) => c.url)).toEqual(["/stats/teams?tournamentId=t1"]);
    expect(result.current.value).toMatchObject({ played: 2, goals: 5 });
    expect(result.current.value.players.get("p1")).toMatchObject({ goals: 3, assists: 1 });
  });

  it("sanciones con el avance del servidor; las multas no se piden sin sesión", async () => {
    const api = backend();
    const { result } = renderApi(api, () => ({
      s: useSanctionRecords(ALL),
      f: useVisibleFines(),
    }));
    await waitFor(() => expect(result.current.value.s.records).toHaveLength(1));
    expect(result.current.value.s.records[0]!.progress).toEqual({
      served: 1,
      remaining: 0,
      completed: true,
    });
    expect(result.current.value.f).toMatchObject({ fines: [], loading: false, error: undefined });
    expect(gets(api, "/fines")).toHaveLength(0);
  });

  it("con sesión, las multas visibles son las que entrega el servidor", async () => {
    const api = backend({ signedIn: true });
    const { result } = renderApi(api, () => useVisibleFines());
    await waitFor(() => expect(result.current.value.fines).toHaveLength(1));
  });

  it("un fallo se informa sin detalles y se puede reintentar", async () => {
    const api = backend({ failDashboard: 1 });
    const { result } = renderApi(api, () => useDashboardSummary());
    await waitFor(() =>
      expect(result.current.value.error).toBe(statusMessage[503] ?? statusMessage[500]),
    );
    expect(result.current.value.summary).toBeUndefined();
    act(() => result.current.value.retry());
    await waitFor(() => expect(result.current.value.summary?.goals).toBe(9));
    expect(result.current.value.error).toBeUndefined();
  });
});

describe("modo api: notificaciones", () => {
  it("marcar como leída envía los ids, actualiza al instante y se confirma con el servidor", async () => {
    const api = backend({ signedIn: true });
    const { result } = renderApi(api, () => useNotifications());
    await waitFor(() => expect(result.current.value.items).toHaveLength(2));
    expect(result.current.value.items.every((n) => !n.read)).toBe(true);
    act(() => result.current.value.markRead(["proximo:m1"]));
    await waitFor(() =>
      expect(result.current.value.items.find((n) => n.id === "proximo:m1")!.read).toBe(true),
    );
    await waitFor(() => expect(gets(api, "/me/notifications")).toHaveLength(2));
    const post = api.calls.find((c) => c.url === "/me/notifications/read");
    expect(post).toEqual({
      method: "POST",
      url: "/me/notifications/read",
      body: { ids: ["proximo:m1"] },
    });
    await waitFor(() =>
      expect(result.current.value.items.map((n) => n.read)).toEqual([true, false]),
    );
  });

  it("el visitante ve las públicas y marcar no llama al servidor", async () => {
    const api = backend();
    const { result } = renderApi(api, () => useNotifications());
    await waitFor(() => expect(result.current.value.items).toHaveLength(2));
    act(() => result.current.value.markRead(["proximo:m1"]));
    await Promise.resolve();
    expect(api.calls.some((c) => c.url === "/me/notifications/read")).toBe(false);
  });

  it("al ingresar, la caché se separa por sesión y se vuelve a pedir", async () => {
    const api = backend();
    const { result } = renderApi(api, () => useNotifications());
    await waitFor(() => expect(result.current.value.items).toHaveLength(2));
    await act(async () => {
      if (result.current.auth.mode === "api") await result.current.auth.login("org@liga.cl", "x");
    });
    await waitFor(() => expect(gets(api, "/me/notifications")).toHaveLength(2));
  });
});

describe("modo demo sin cambios", () => {
  it("el panel y la clasificación se siguen calculando con los datos locales", () => {
    const { result } = renderHook(
      () => {
        const league = useLeague();
        const t = league.tournaments.find((x) => x.format === "liga")!;
        return { league, dash: useDashboardSummary(), standings: useStandings(t) };
      },
      {
        wrapper: ({ children }: { children: ReactNode }) =>
          createElement(QueryClientProvider, {
            client: new QueryClient(),
            children: createElement(AuthProvider, {
              mode: "demo",
              children: createElement(LeagueProvider, {
                repository: { ...localRepository, load: () => undefined, save: () => {} },
                children,
              }),
            }),
          }),
      },
    );
    const { league, dash, standings } = result.current;
    expect(dash.loading).toBe(false);
    expect(dash.summary!.teams).toBe(dashboardSummary(league).teams);
    expect(standings.rows.length).toBeGreaterThan(0);
  });
});
