import { createElement, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, renderHook, screen, waitFor } from "@testing-library/react";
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
  useReferees,
  useSanctionRecords,
  useStandings,
  useStatsData,
  useVisibleFines,
} from "./server-data";
import { LeagueProvider, useLeague } from "./store";
import { createHttpClient } from "@/api/http";
import { fetchAllFines, markNotificationsRead, toGroupRows, toMatch } from "@/api/derived-reads";
import { StatsPage } from "@/features/stats/StatsPage";
import { DisciplinePage } from "@/features/discipline/DisciplinePage";
import { DeleteMatchDialog } from "@/features/matches/components/DeleteMatchDialog";
import { DeleteTeamDialog } from "@/features/teams/components/DeleteTeamDialog";
import { DeleteTournamentDialog } from "@/features/tournaments/components/DeleteTournamentDialog";
import { MatchFormDialog } from "@/features/matches/components/MatchFormDialog";
import { TeamProfile } from "@/features/teams/components/TeamProfile";
import { PlayerProfile } from "@/features/players/components/PlayerProfile";
import { useRemoteStatus } from "./remote-status";
import type { Match, TeamRecord, Tournament } from "./types";

vi.mock("@tanstack/react-router", async (original) => ({
  ...(await original<typeof import("@tanstack/react-router")>()),
  useNavigate: () => vi.fn(),
  Link: ({ children }: { children: ReactNode }) => createElement("a", null, children),
}));
const toastError = vi.hoisted(() => vi.fn());
vi.mock("sonner", () => ({ toast: { error: toastError, success: vi.fn() } }));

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

const TEAMS = [
  {
    id: "a",
    name: "Halcones",
    short: "HAL",
    coach: "",
    description: "",
    color: "#fff",
    status: "activo",
    createdAt: "2026-01-01",
  },
];
const PLAYERS = [
  {
    id: "p1",
    firstName: "Ana",
    lastName: "Pérez",
    teamId: "a",
    position: "DEL",
    number: 9,
    nationality: "CL",
    status: "activo",
  },
];

/** Backend simulado: registra cada petición y responde según el Bearer. */
function backend(
  opts: {
    failDashboard?: number;
    signedIn?: boolean;
    user?: object;
    fail?: string;
    empty?: boolean;
    matches?: object[];
    tournaments?: object[];
  } = {},
) {
  const me = { ...org, ...opts.user };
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
        ? json(200, { accessToken: "t", expiresIn: 600, user: me })
        : json(401, { title: "x", status: 401 });
    if (url === "/auth/login") return json(200, { accessToken: "t", expiresIn: 600, user: org });
    if (url === "/auth/me") return json(200, me);
    if (opts.fail && url.startsWith(opts.fail))
      return json(503, { title: "detalle interno", status: 503 });
    if (opts.empty && (url.startsWith("/stats/") || url === "/users/referees"))
      return json(200, []);
    if (url === "/tournaments" && opts.tournaments) return json(200, opts.tournaments);
    if (url === "/teams") return json(200, TEAMS);
    if (/^\/(teams|seasons|tournaments)(\?|$)/.test(url)) return json(200, []);
    const events = /^\/matches\/(.+)\/events$/.exec(url);
    if (events)
      return json(200, [
        {
          id: `e-${events[1]}`,
          matchId: events[1],
          type: "gol",
          minute: 12,
          teamId: "a",
          playerId: "p1",
        },
        {
          id: `o-${events[1]}`,
          matchId: events[1],
          type: "roja",
          minute: 80,
          teamId: "b",
          playerId: "otro",
        },
      ]);
    if (method === "GET" && url.startsWith("/matches") && opts.matches)
      return json(200, { items: opts.matches, page: 1, pageSize: 100, total: opts.matches.length });
    if (method === "DELETE") return json(409, { title: "Tiene historial deportivo.", status: 409 });
    if (url.startsWith("/matches"))
      return json(200, { items: [], page: 1, pageSize: 100, total: 0 });
    if (url.startsWith("/players"))
      return json(200, { items: PLAYERS, page: 1, pageSize: 100, total: PLAYERS.length });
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
    if (url === "/users/referees") return json(200, [{ id: "r1", name: "Rita Árbitra" }]);
    if (url.startsWith("/fines"))
      return staff
        ? json(200, {
            items: [
              {
                id: "f1",
                playerId: "p1",
                amount: 5000,
                reason: "Roja",
                date: "2026-03-01",
                status: "pendiente",
              },
            ],
            page: 1,
            pageSize: 100,
            total: 1,
          })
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

function renderScreen(api: ReturnType<typeof backend>, screenNode: ReactNode) {
  // Como en la aplicación: la página se muestra cuando los datos base ya están en el store.
  const Gate = () => {
    const auth = useAuth();
    const remote = useRemoteStatus();
    return auth.mode === "api" && auth.status === "ready" && remote.status === "ready"
      ? screenNode
      : null;
  };
  return render(
    createElement(QueryClientProvider, {
      client: new QueryClient({ defaultOptions: { queries: { retry: false } } }),
      children: createElement(AuthProvider, {
        mode: "api",
        session: api.session,
        children: createElement(LeagueProvider, {
          repository: emptyRepository,
          children: createElement(Gate),
        }),
      }),
    }),
  );
}

describe("repositorio y adaptadores", () => {
  it("multas: recorre todas las páginas", async () => {
    const urls: string[] = [];
    const http = createHttpClient({
      baseUrl: "",
      fetchImpl: vi.fn(async (input: string | URL | Request) => {
        urls.push(String(input));
        const first = String(input).includes("page=1&");
        const items = Array.from({ length: first ? 100 : 20 }, () => ({}));
        return json(200, { items, page: 1, pageSize: 100, total: 120 });
      }),
    });
    expect(await fetchAllFines(http)).toHaveLength(120);
    expect(urls).toEqual(["/fines?page=1&pageSize=100", "/fines?page=2&pageSize=100"]);
  });

  it("marcar leídas respeta el máximo de 200 ids por petición", async () => {
    const sizes: number[] = [];
    const http = createHttpClient({
      baseUrl: "",
      fetchImpl: vi.fn(async (_: string | URL | Request, init?: RequestInit) => {
        sizes.push(JSON.parse(String(init!.body)).ids.length);
        return json(204);
      }),
    });
    await markNotificationsRead(
      http,
      Array.from({ length: 450 }, (_, i) => `multa:${i}`),
    );
    expect(sizes).toEqual([200, 200, 50]);
  });

  it("agrupa filas en el orden del servidor, también con grupos sin filas", () => {
    const g = toGroupRows([
      { ...row("x", 1, 0, 1, 0), group: 2 },
      { ...row("y", 0, 1, 0, 1), group: 0 },
    ]);
    expect(Array.from(g, (r) => r.map((x) => x.teamId))).toEqual([["y"], [], ["x"]]);
  });

  it("las notas privadas omitidas por el servidor quedan vacías", () => {
    expect(toMatch({ id: "m" } as Parameters<typeof toMatch>[0]).notes).toBe("");
  });
});

describe("permisos por rol", () => {
  it.each([
    ["admin", { roles: ["admin"] }, 1],
    ["organizador", { roles: ["organizador"] }, 1],
    ["delegado con equipo", { roles: ["delegado"], teamId: "a" }, 1],
    ["árbitro", { roles: ["arbitro"] }, 0],
  ])("multas: %s", async (_, user, requests) => {
    const api = backend({ signedIn: true, user });
    const { result } = renderApi(api, () => useVisibleFines());
    await waitFor(() => expect(result.current.value.loading).toBe(false));
    expect(result.current.value.error).toBeUndefined();
    expect(gets(api, "/fines")).toHaveLength(requests);
    expect(result.current.value.fines).toHaveLength(requests);
  });

  it("el filtro por jugador se aplica en el servidor", async () => {
    const api = backend();
    renderApi(api, () => useSanctionRecords(ALL, "p1"));
    await waitFor(() => expect(gets(api, "/sanctions")).toHaveLength(1));
    expect(gets(api, "/sanctions")[0]!.url).toContain("playerId=p1");
  });

  it("si marcar leída falla se avisa y vuelve a quedar sin leer", async () => {
    const api = backend({ signedIn: true, fail: "/me/notifications/read" });
    const { result } = renderApi(api, () => useNotifications());
    await waitFor(() => expect(result.current.value.items).toHaveLength(2));
    act(() => result.current.value.markRead(["multa:f1"]));
    await waitFor(() => expect(toastError).toHaveBeenCalled());
    expect(JSON.stringify(toastError.mock.calls)).not.toContain("detalle interno");
    await waitFor(() => expect(result.current.value.items.every((n) => !n.read)).toBe(true));
  });
});

describe("árbitros", () => {
  it.each([
    ["admin", ["admin"], 1],
    ["organizador", ["organizador"], 1],
    ["delegado", ["delegado"], 0],
    ["árbitro", ["arbitro"], 0],
  ])("%s: la lista solo se pide con permiso de programar", async (_, roles, n) => {
    const api = backend({ signedIn: true, user: { roles } });
    const { result } = renderApi(api, () => useReferees());
    await waitFor(() =>
      expect(result.current.auth).toMatchObject({ status: "ready", user: { id: "u1" } }),
    );
    await waitFor(() => expect(result.current.value.referees).toHaveLength(n));
    expect(gets(api, "/users/referees")).toHaveLength(n);
    expect(result.current.value.nameOf("r1")).toBe(n ? "Rita Árbitra" : "asignado");
    expect(result.current.value.nameOf("u1")).toBe("Org");
    expect(result.current.value.nameOf(undefined)).toBeUndefined();
  });

  it("el visitante no pide la lista", async () => {
    const api = backend();
    const { result } = renderApi(api, () => useReferees());
    await waitFor(() => expect(result.current.auth).toMatchObject({ status: "ready" }));
    expect(gets(api, "/users/referees")).toHaveLength(0);
    expect(result.current.value.error).toBeUndefined();
  });

  it("el formulario ofrece los árbitros del servidor y guarda el elegido", async () => {
    const api = backend({ signedIn: true, user: { roles: ["admin"] } });
    renderScreen(api, createElement(MatchFormDialog, { open: true, onOpenChange: () => {} }));
    const select = await screen.findByLabelText("Árbitro / planillero", {}, { timeout: 4000 });
    await waitFor(() => expect(gets(api, "/users/referees")).toHaveLength(1));
    // jsdom no abre el desplegable de Radix: se usa su <select> nativo equivalente.
    const native = select.parentElement!.querySelector("select")!;
    await waitFor(() => expect(native).toHaveTextContent("Rita Árbitra"));
    fireEvent.change(native, { target: { value: "r1" } });
    expect(select).toHaveTextContent("Rita Árbitra");
    fireEvent.submit(select.closest("form")!);
    await waitFor(() =>
      expect(
        api.calls.find((c) => c.method === "POST" && c.url === "/matches")?.body,
      ).toMatchObject({ refereeId: "r1" }),
    );
  });

  it("si la lista falla se informa y se puede reintentar; vacía lo explica", async () => {
    const failing = backend({ signedIn: true, fail: "/users/referees" });
    const { unmount } = renderScreen(
      failing,
      createElement(MatchFormDialog, { open: true, onOpenChange: () => {} }),
    );
    expect(await screen.findByText("Reintentar", {}, { timeout: 4000 })).toBeInTheDocument();
    expect(screen.queryByText("No hay árbitros activos registrados.")).toBeNull();
    unmount();
    const empty = backend({ signedIn: true, empty: true });
    renderScreen(empty, createElement(MatchFormDialog, { open: true, onOpenChange: () => {} }));
    expect(
      await screen.findByText("No hay árbitros activos registrados.", {}, { timeout: 4000 }),
    ).toBeInTheDocument();
  });
});

describe("pantallas en modo api", () => {
  it("estadísticas: con error no hay ceros ni tablas, solo el aviso y el reintento", async () => {
    renderScreen(backend({ fail: "/stats/teams" }), createElement(StatsPage));
    expect(await screen.findByRole("button", { name: "Reintentar" })).toBeInTheDocument();
    expect(screen.queryByText("Partidos jugados")).toBeNull();
    expect(screen.queryByText("detalle interno")).toBeNull();
  });

  it("estadísticas: sin resultados muestra los estados vacíos", async () => {
    renderScreen(backend({ empty: true }), createElement(StatsPage));
    expect(
      await screen.findByText("No hay partidos finalizados en este alcance."),
    ).toBeInTheDocument();
  });

  it("disciplina: avance del servidor y, en modo api, sin escrituras locales ni para admin", async () => {
    renderScreen(
      backend({ signedIn: true, user: { roles: ["admin"] } }),
      createElement(DisciplinePage),
    );
    expect(await screen.findByText("Cumplida", {}, { timeout: 4000 })).toBeInTheDocument();
    expect(screen.queryByText("Registrar sanción")).toBeNull();
    expect(screen.queryByText("Marcar pagada")).toBeNull();
  });

  it("disciplina: el visitante no ve multas", async () => {
    renderScreen(backend(), createElement(DisciplinePage));
    expect(await screen.findByText("Cumplida", {}, { timeout: 4000 })).toBeInTheDocument();
    expect(screen.queryByText(/Multas/)).toBeNull();
  });

  it("los perfiles de equipo y jugador muestran los valores del servidor", async () => {
    const { unmount } = renderScreen(backend(), createElement(TeamProfile, { teamId: "a" }));
    expect(await screen.findByText("50% de efectividad")).toBeInTheDocument();
    unmount();
    renderScreen(backend(), createElement(PlayerProfile, { playerId: "p1" }));
    expect(await screen.findByText("1.50 por partido")).toBeInTheDocument();
  });
});

describe("historial y eliminación en modo api", () => {
  const played = (id: string, status: string, squad = ["p1"]) =>
    ({
      id,
      tournamentId: "t1",
      stage: "liga",
      round: 1,
      homeId: "a",
      awayId: "b",
      date: "2026-03-01",
      time: "16:00",
      venue: "",
      status,
      homeGoals: 1,
      awayGoals: 0,
      homeSquad: squad,
      awaySquad: [],
    }) as unknown as Match;
  const admin = { signedIn: true, user: { roles: ["admin"] }, tournaments: [LIGA] };
  const noop = () => {};

  it("el perfil muestra solo los eventos del jugador y solo pide los de partidos jugados", async () => {
    const api = backend({
      ...admin,
      matches: [
        played("m1", "finalizado"),
        played("m2", "programado"),
        played("m3", "finalizado", []),
      ],
    });
    renderScreen(api, createElement(PlayerProfile, { playerId: "p1" }));
    expect(await screen.findByText("12' Gol", {}, { timeout: 4000 })).toBeInTheDocument();
    expect(screen.queryByText(/80'/)).toBeNull();
    const asked = api.calls.filter((c) => c.url.endsWith("/events")).map((c) => c.url);
    expect(asked).toEqual(["/matches/m1/events"]);
  });

  it("si los eventos fallan se informa y el partido sigue visible", async () => {
    const api = backend({
      ...admin,
      matches: [played("m1", "finalizado")],
      fail: "/matches/m1/events",
    });
    renderScreen(api, createElement(PlayerProfile, { playerId: "p1" }));
    expect(await screen.findByText("Reintentar", {}, { timeout: 4000 })).toBeInTheDocument();
    expect(screen.getByText("Historial")).toBeInTheDocument();
    expect(screen.queryByText("Aún no ha sido convocado a ningún partido.")).toBeNull();
  });

  it.each([
    ["equipo", "finalizado", /no permite\s+eliminarlo/],
    ["torneo", "suspendido", /no permite\s+eliminarlo/],
    ["partido", "en-vivo", /no permite\s+eliminarlo/],
    ["equipo", "programado", /Solo se elimina si no tiene historial/],
    ["torneo", "programado", /Solo se elimina si no tiene historial/],
  ])(
    "%s con partido %s: el aviso no promete lo que el servidor impide",
    async (kind, status, text) => {
      toastError.mockReset();
      const m = played("m1", status);
      const onDeleted = vi.fn();
      const dialog =
        kind === "equipo"
          ? createElement(DeleteTeamDialog, {
              team: TEAMS[0] as TeamRecord,
              onOpenChange: noop,
              onDeleted,
            })
          : kind === "torneo"
            ? createElement(DeleteTournamentDialog, {
                tournament: { ...LIGA, teamIds: ["a"] },
                onOpenChange: noop,
                onDeleted,
              })
            : createElement(DeleteMatchDialog, { match: m, onOpenChange: noop, onDeleted });
      renderScreen(backend({ ...admin, matches: [m] }), dialog);
      expect(await screen.findByText(text, {}, { timeout: 4000 })).toBeInTheDocument();
      expect(screen.queryByText("Eliminar de todas formas")).toBeNull();
      // El 409 muestra el motivo del servidor y no se anuncia como eliminado.
      fireEvent.click(screen.getByRole("button", { name: `Eliminar ${kind}` }));
      await waitFor(() =>
        expect(toastError).toHaveBeenCalledWith("No se pudo eliminar", {
          description: "Tiene historial deportivo.",
        }),
      );
      expect(onDeleted).not.toHaveBeenCalled();
    },
  );
});
