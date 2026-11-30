import { createElement, useEffect, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, renderHook, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError, statusMessage } from "@/api/errors";
import { createSession, CSRF_COOKIE } from "@/api/session";
import { AuthProvider } from "@/features/auth/auth";
import { useAuth } from "@/features/auth/auth-state";
import { useActions, writeError } from "./actions";
import { emptyRepository, localRepository } from "./persistence";
import { useRemoteStatus } from "./remote-status";
import { useMatchEvents, useStandings } from "./server-data";
import { LeagueProvider, useLeague } from "./store";
import type { Tournament } from "./types";

const toastError = vi.hoisted(() => vi.fn());
vi.mock("sonner", () => ({ toast: { error: toastError, success: vi.fn() } }));
beforeEach(() => toastError.mockReset());

type Row = Record<string, unknown> & { id: string };
const admin = {
  id: "u1",
  name: "Admin",
  email: "a@liga.cl",
  active: true,
  preferences: {},
  roles: ["admin"],
};
const LIGA = { id: "t1", name: "Liga", format: "liga", teamIds: [], status: "en-curso" };

/** Servidor con estado: lo que se lee es lo que se escribió (como tras recargar la aplicación). */
function server(fail?: (method: string, path: string) => Response | undefined) {
  const db: Record<string, Row[]> = {
    teams: [],
    players: [],
    seasons: [],
    tournaments: [{ ...LIGA }],
    matches: [],
    events: [],
  };
  const writes: { method: string; path: string; body: unknown; ifMatch: string | undefined }[] = [];
  let n = 0;
  const json = (status: number, body?: unknown) =>
    new Response(body === undefined ? null : JSON.stringify(body), { status });
  const fetchImpl = vi.fn(async (input: string | URL | Request, init?: RequestInit) => {
    const url = new URL(String(input).replace("/api/v1", ""), "https://x.test");
    const path = url.pathname;
    const method = init?.method ?? "GET";
    const body = init?.body ? JSON.parse(String(init.body)) : undefined;
    await Promise.resolve();
    if (path === "/auth/refresh")
      return json(200, { accessToken: "t", expiresIn: 600, user: admin });
    if (path === "/auth/me") return json(200, admin);
    if (path === "/auth/logout") return json(204);
    if (method !== "GET") {
      writes.push({
        method,
        path,
        body,
        ifMatch: (init?.headers as Record<string, string>)["If-Match"],
      });
      const error = fail?.(method, path);
      if (error) return error;
    }
    const [, table, id, sub] = path.split("/") as [string, string, string?, string?];
    if (path.endsWith("/standings"))
      return json(200, {
        rows: db["events"]!.map(() => ({
          teamId: "a",
          played: 1,
          won: 1,
          drawn: 0,
          lost: 0,
          goalsFor: 1,
          goalsAgainst: 0,
          points: 3,
        })),
      });
    if (sub === "events") {
      if (method === "GET") return json(200, db["events"]);
      const e = { ...body, id: `e${++n}`, matchId: id };
      db["events"]!.push(e);
      return json(201, e);
    }
    const rows = db[table];
    if (!rows) return json(404, { title: "x", status: 404 });
    const version = `v${++n}`;
    if (method === "POST" && !id) {
      const item = {
        ...body,
        id: `${table}-${n}`,
        version,
        ...(table === "tournaments" ? { teamIds: [], status: "borrador" } : {}),
        ...(table === "matches" ? { status: "programado", homeSquad: [], awaySquad: [] } : {}),
      };
      rows.push(item);
      return json(201, item);
    }
    const row = rows.find((r) => r.id === id);
    if (method === "POST" && sub === "teams") (row!["teamIds"] as string[]).push(body.teamId);
    if (method === "PUT" || method === "PATCH") Object.assign(row!, body, { version });
    if (method === "DELETE") {
      db[table] = rows.filter((r) => r.id !== id);
      return json(204);
    }
    if (method !== "GET") return json(200, row);
    return json(
      200,
      table === "players" || table === "matches"
        ? { items: rows, page: 1, pageSize: 100, total: rows.length }
        : rows,
    );
  });
  return { db, writes, session: createSession({ fetchImpl, cookies: () => `${CSRF_COOKIE}=c` }) };
}

async function open(api: ReturnType<typeof server>) {
  let mounts = 0;
  const Page = ({ children }: { children: ReactNode }) => {
    const auth = useAuth();
    const remote = useRemoteStatus();
    const ready = auth.mode === "api" && auth.status === "ready" && remote.status === "ready";
    return ready ? createElement(Mounted, null, children) : null;
  };
  const Mounted = ({ children }: { children?: ReactNode }) => {
    useEffect(() => void mounts++, []);
    return children;
  };
  const hook = renderHook(
    () => ({
      league: useLeague(),
      act: useActions(),
      auth: useAuth(),
      standings: useStandings(LIGA as unknown as Tournament),
      events: useMatchEvents("m1"),
    }),
    {
      wrapper: ({ children }: { children: ReactNode }) =>
        createElement(QueryClientProvider, {
          client: queryClient,
          children: createElement(AuthProvider, {
            mode: "api",
            session: api.session,
            children: createElement(LeagueProvider, {
              repository: emptyRepository,
              children: createElement(Page, null, children),
            }),
          }),
        }),
    },
  );
  await waitFor(() => expect(hook.result.current?.league.currentUser?.id).toBe("u1"));
  return { ...hook, mounts: () => mounts };
}
let queryClient: QueryClient;
beforeEach(() => {
  queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
});

const TEAM = {
  name: "Halcones",
  coach: "",
  description: "",
  color: "#fff",
  status: "activo",
} as const;
const PLAYER = {
  firstName: "Ana",
  lastName: "Pérez",
  teamId: "a",
  position: "DEL",
  number: 9,
  birthDate: "",
  nationality: "CL",
  status: "activo",
} as const;
const SEASON = {
  name: "2027",
  startDate: "2027-01-01",
  endDate: "2027-12-31",
  status: "planificada",
} as const;

describe("escrituras en modo api", () => {
  it("equipo: crear, editar con If-Match y eliminar; la página no se desmonta", async () => {
    const api = server();
    const { result, mounts } = await open(api);
    await act(() => result.current.act.createTeam({ ...TEAM }));
    await waitFor(() => expect(result.current.league.teams).toHaveLength(1));
    const id = result.current.league.teams[0]!.id;
    const version = api.db["teams"]![0]!["version"];
    const loaded = { ...result.current.league.teams[0]!, name: "Halcones FC" };
    await act(() => result.current.act.updateTeam(id, loaded));
    await waitFor(() => expect(result.current.league.teams[0]!.name).toBe("Halcones FC"));
    expect(api.writes[1]).toMatchObject({ method: "PUT", ifMatch: `"${version}"` });
    // Solo campos del contrato (el backend rechaza los desconocidos).
    expect(Object.keys(api.writes[1]!.body as object).sort()).toEqual(["color", "name", "status"]);
    await act(() => result.current.act.deleteTeam(id));
    await waitFor(() => expect(result.current.league.teams).toHaveLength(0));
    expect(mounts()).toBe(1);
  });

  it("jugador, temporada y torneo con sus inscripciones", async () => {
    const api = server();
    const { result } = await open(api);
    await act(() => result.current.act.savePlayer({ ...PLAYER }));
    await act(() => result.current.act.saveSeason({ ...SEASON }));
    await act(() =>
      result.current.act.saveTournament({
        name: "Copa",
        description: "",
        seasonId: "s",
        format: "liga",
        startDate: "2027-01-01",
        endDate: "2027-12-31",
        status: "borrador",
        teamIds: ["a", "b"],
        groupCount: 2,
      }),
    );
    await waitFor(() =>
      expect(result.current.league.tournaments.find((t) => t.name === "Copa")?.teamIds).toEqual([
        "a",
        "b",
      ]),
    );
    expect(result.current.league.players[0]).toMatchObject({ firstName: "Ana", birthDate: "" });
    expect(result.current.league.seasons[0]).toMatchObject({ name: "2027" });
    const body = api.writes.find((w) => w.path === "/tournaments")!.body as object;
    for (const k of ["teamIds", "status", "groupCount"]) expect(body).not.toHaveProperty(k);
  });

  it("una inscripción rechazada no oculta que el torneo se creó", async () => {
    const api = server((_, p) =>
      p.endsWith("/teams") && p !== "/teams"
        ? new Response(JSON.stringify({ title: "Equipo inactivo.", status: 422 }), { status: 422 })
        : undefined,
    );
    const { result } = await open(api);
    let res: { ok: boolean } | undefined;
    await act(async () => {
      res = await result.current.act.saveTournament({
        ...(LIGA as unknown as Tournament),
        teamIds: ["a"],
      });
    });
    expect(res!.ok).toBe(true);
    expect(toastError.mock.calls[0]![1]).toEqual({ description: "Equipo inactivo." });
  });

  it("partido: programar, convocar, iniciar y registrar un gol actualiza eventos y tabla", async () => {
    const api = server();
    const { result } = await open(api);
    await act(() =>
      result.current.act.saveMatch({
        tournamentId: "t1",
        stage: "liga",
        round: 1,
        group: undefined,
        homeId: "a",
        awayId: "b",
        date: "2027-02-01",
        time: "16:00",
        venue: "",
        refereeId: undefined,
      }),
    );
    await waitFor(() => expect(result.current.league.matches).toHaveLength(1));
    const id = result.current.league.matches[0]!.id;
    await act(() => result.current.act.setSquad(id, "home", ["p1", "p1"]));
    await act(() => result.current.act.setMatchStatus(id, "en-vivo"));
    await waitFor(() => expect(result.current.league.matches[0]!.status).toBe("en-vivo"));
    expect(result.current.standings.rows).toHaveLength(0);
    await act(() =>
      result.current.act.addEvent(id, {
        type: "gol",
        minute: 10,
        teamId: "a",
        playerId: "p1",
        assistPlayerId: undefined,
        playerInId: undefined,
      }),
    );
    await waitFor(() => expect(result.current.events.events).toHaveLength(1));
    await waitFor(() => expect(result.current.standings.rows[0]).toMatchObject({ pts: 3 }));
    expect(api.writes.map((w) => w.body)).toContainEqual({ side: "home", playerIds: ["p1"] });
  });

  it("errores: por campo, regla del servidor y red, sin cambios locales", async () => {
    let answer: Response | undefined;
    const api = server(() => answer);
    const { result } = await open(api);
    answer = new Response(
      JSON.stringify({ title: "x", status: 400, errors: { Name: ["Ya existe."] } }),
      { status: 400 },
    );
    await act(async () =>
      expect(await result.current.act.createTeam({ ...TEAM })).toEqual({
        ok: false,
        errors: { name: "Ya existe." },
      }),
    );
    answer = new Response(JSON.stringify({ title: "Tiene historial.", status: 409 }), {
      status: 409,
    });
    await act(async () =>
      expect(await result.current.act.deletePlayer("p")).toEqual({
        ok: false,
        error: "Tiene historial.",
      }),
    );
    expect(result.current.league.teams).toEqual([]);
    expect(writeError(new ApiError({ title: "SqlException…", status: 500 }))).toBe(
      statusMessage[500],
    );
    expect(writeError(new TypeError("fetch"))).toContain("No se pudo conectar");
  });

  it("un doble envío no crea dos veces", async () => {
    const api = server();
    const { result } = await open(api);
    await act(async () => {
      const [a, b] = await Promise.all([
        result.current.act.createTeam({ ...TEAM }),
        result.current.act.createTeam({ ...TEAM }),
      ]);
      expect([a.ok, b.ok]).toEqual([true, false]);
    });
    expect(api.db["teams"]).toHaveLength(1);
  });

  it("el store no acepta cambios locales, ni siendo administrador", async () => {
    const { result } = await open(server());
    const l = result.current.league;
    expect([
      l.createTeam({ ...TEAM }).ok,
      l.savePlayer({ ...PLAYER }).ok,
      l.saveSeason({ ...SEASON }).ok,
      l.updateProfile({ name: "x", photoUrl: undefined, preferences: {} }).ok,
    ]).toEqual([false, false, false, false]);
  });

  it("persistencia: una aplicación nueva lee lo guardado; al cerrar sesión deja de haber usuario", async () => {
    const api = server();
    const first = await open(api);
    await act(() => first.result.current.act.createTeam({ ...TEAM }));
    first.unmount();
    queryClient = new QueryClient();
    const second = await open(api);
    expect(second.result.current.league.teams.map((t) => t.name)).toEqual(["Halcones"]);
    await act(async () => void (await second.result.current.league.logout()));
    await waitFor(() => expect(second.result.current.league.currentUser).toBeUndefined());
  });
});

it("modo demo: las acciones siguen usando el store local", async () => {
  const { result } = renderHook(() => ({ league: useLeague(), act: useActions() }), {
    wrapper: ({ children }: { children: ReactNode }) =>
      createElement(QueryClientProvider, {
        client: queryClient,
        children: createElement(AuthProvider, {
          mode: "demo",
          children: createElement(LeagueProvider, {
            repository: { ...localRepository, load: () => undefined, save: () => {} },
            children,
          }),
        }),
      }),
  });
  await act(() => result.current.act.createTeam({ ...TEAM, name: "Equipo Demo Nuevo" }));
  expect(result.current.league.teams[0]!.name).toBe("Equipo Demo Nuevo");
});
