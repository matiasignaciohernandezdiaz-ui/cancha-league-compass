import { StrictMode, createElement, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, renderHook, screen, waitFor } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { Role } from "@/features/league/types";
import { createSession, CSRF_COOKIE } from "@/api/session";
import { statusMessage } from "@/api/errors";
import { can } from "@/features/league/permissions";
import { LeagueProvider, useLeague } from "@/features/league/store";
import { emptyRepository, localRepository } from "@/features/league/persistence";
import { AuthProvider } from "./auth";
import { useAuth } from "./auth-state";

const navigate = vi.fn();
vi.mock("@tanstack/react-router", async (original) => ({
  ...(await original<typeof import("@tanstack/react-router")>()),
  useNavigate: () => navigate,
}));
const toastError = vi.fn();
vi.mock("sonner", () => ({
  toast: { error: (...a: unknown[]) => toastError(...a), success: vi.fn() },
}));

const { ApiLoginPage } = await import("@/features/users/LoginPage");
const { loginError } = await import("@/features/users/login-error");

const TEAM = "11111111-1111-1111-1111-111111111111";
const dto = (roles: Role[], extra: Record<string, unknown> = {}) => ({
  id: "22222222-2222-2222-2222-222222222222",
  name: "Paula Méndez",
  email: "paula@liga.cl",
  active: true,
  preferences: {},
  roles,
  version: "AAAA",
  ...extra,
});

/** Backend simulado con cookie de refresh: `signedIn` indica si el navegador tiene sesión. */
function backend(
  user = dto(["organizador"]),
  opts: { signedIn?: boolean; loginStatus?: number } = {},
) {
  let signedIn = opts.signedIn ?? false;
  let valid = "t0";
  let n = 0;
  const calls: string[] = [];
  const res = (status: number, body?: unknown) =>
    new Response(body === undefined ? null : JSON.stringify(body), { status });
  const fetchImpl = vi.fn(async (input: string | URL | Request, init?: RequestInit) => {
    const url = String(input).replace("/api/v1", "");
    calls.push(url);
    await Promise.resolve();
    const auth = (init?.headers as Record<string, string>)["Authorization"];
    if (url === "/auth/login") {
      if (opts.loginStatus)
        return res(opts.loginStatus, {
          title: "Correo o contraseña incorrectos.",
          status: opts.loginStatus,
        });
      signedIn = true;
      return res(200, { accessToken: valid, expiresIn: 600, user });
    }
    if (url === "/auth/refresh") {
      if (!signedIn)
        return res(401, { title: "Tu sesión expiró. Vuelve a ingresar.", status: 401 });
      valid = `t${++n}`;
      return res(200, { accessToken: valid, expiresIn: 600, user });
    }
    if (url === "/auth/logout") {
      signedIn = false;
      return res(204);
    }
    // Listas públicas (bloque 4): vacías en este backend simulado.
    if (/^\/(teams|seasons|tournaments)(\?|$)/.test(url)) return res(200, []);
    if (url.startsWith("/players") || url.startsWith("/matches"))
      return res(200, { items: [], page: 1, pageSize: 100, total: 0 });
    return auth === `Bearer ${valid}` ? res(200, url === "/auth/me" ? user : {}) : res(401);
  });
  const session = createSession({ fetchImpl, cookies: () => `${CSRF_COOKIE}=c` });
  return { session, calls, fetchImpl, revoke: () => ((signedIn = false), (valid = "revocado")) };
}

const wrapper =
  (session: ReturnType<typeof backend>["session"], strict = false) =>
  ({ children }: { children: ReactNode }) => {
    const tree = createElement(AuthProvider, { mode: "api", session, children });
    return strict ? createElement(StrictMode, null, tree) : tree;
  };

afterEach(() => {
  navigate.mockReset();
  toastError.mockReset();
});

describe("recuperación de la sesión al iniciar", () => {
  it("una sola renovación y una consulta de /auth/me, aun con StrictMode", async () => {
    const api = backend(dto(["admin"]), { signedIn: true });
    const { result } = renderHook(() => useAuth(), { wrapper: wrapper(api.session, true) });
    expect(result.current).toMatchObject({ mode: "api", status: "loading" });
    await waitFor(() => expect(result.current).toMatchObject({ status: "ready" }));
    expect(result.current.mode === "api" && result.current.user?.name).toBe("Paula Méndez");
    expect(api.calls.filter((c) => c === "/auth/refresh")).toHaveLength(1);
    expect(api.calls.filter((c) => c === "/auth/me")).toHaveLength(1);
  });

  it("sin cookie de sesión queda como visitante, sin consultar /auth/me", async () => {
    const api = backend(undefined, { signedIn: false });
    const { result } = renderHook(() => useAuth(), { wrapper: wrapper(api.session) });
    await waitFor(() => expect(result.current).toMatchObject({ status: "ready", user: undefined }));
    expect(api.calls).toEqual(["/auth/refresh"]);
    expect(toastError).not.toHaveBeenCalled();
  });
});

describe("login, logout y sesión expirada", () => {
  it("el login real deja al usuario en sesión y el logout lo cierra sin aviso de expiración", async () => {
    const api = backend();
    const { result } = renderHook(() => useAuth(), { wrapper: wrapper(api.session) });
    await waitFor(() => expect(result.current).toMatchObject({ status: "ready" }));
    if (result.current.mode !== "api") throw new Error("modo api esperado");
    await act(() =>
      (result.current.mode === "api"
        ? result.current.login("paula@liga.cl", "x")
        : Promise.resolve()
      ).then(() => {}),
    );
    expect(result.current.mode === "api" && result.current.user?.email).toBe("paula@liga.cl");
    await act(() => (result.current.mode === "api" ? result.current.logout() : Promise.resolve()));
    expect(result.current.mode === "api" && result.current.user).toBeUndefined();
    expect(api.calls.at(-1)).toBe("/auth/logout");
    expect(toastError).not.toHaveBeenCalled();
  });

  it("si la sesión se revoca en el servidor, la siguiente petición la cierra y se avisa una vez", async () => {
    const api = backend(dto(["admin"]), { signedIn: true });
    const { result } = renderHook(() => useAuth(), { wrapper: wrapper(api.session) });
    await waitFor(() => expect(result.current.mode === "api" && result.current.user).toBeTruthy());
    api.revoke();
    await act(() => api.session.http.request("GET", "/users").catch(() => undefined));
    expect(result.current.mode === "api" && result.current.user).toBeUndefined();
    expect(toastError).toHaveBeenCalledTimes(1);
    expect(toastError).toHaveBeenCalledWith(statusMessage[401]);
  });
});

describe("permisos con los roles reales del backend", () => {
  const actorFor = async (user: ReturnType<typeof dto>) => {
    const api = backend(user, { signedIn: true });
    const { result } = renderHook(() => useLeague(), {
      wrapper: ({ children }: { children: ReactNode }) =>
        createElement(QueryClientProvider, {
          client: new QueryClient({ defaultOptions: { queries: { retry: false } } }),
          children: createElement(AuthProvider, {
            mode: "api",
            session: api.session,
            children: createElement(LeagueProvider, { repository: emptyRepository, children }),
          }),
        }),
    });
    await waitFor(() => expect(result.current.currentUser).toBeTruthy());
    return result;
  };

  it("cada rol obtiene sus permisos y sus restricciones de propiedad", async () => {
    const admin = (await actorFor(dto(["admin"]))).current.actor;
    expect(can(admin, "users.manage")).toBe(true);
    const org = (await actorFor(dto(["organizador"]))).current.actor;
    expect([can(org, "competition.manage"), can(org, "users.manage")]).toEqual([true, false]);
    const del = (await actorFor(dto(["delegado"], { teamId: TEAM }))).current.actor;
    expect([
      can(del, "team.edit", { teamId: TEAM }),
      can(del, "team.edit", { teamId: "otro" }),
      can(del, "competition.manage"),
    ]).toEqual([true, false, false]);
    const arb = await actorFor(dto(["arbitro"]));
    const id = arb.current.currentUser!.id;
    expect([
      can(arb.current.actor, "match.operate", { match: { refereeId: id } }),
      can(arb.current.actor, "match.operate", { match: { refereeId: "otro" } }),
    ]).toEqual([true, false]);
    const both = (await actorFor(dto(["delegado", "arbitro"], { teamId: TEAM }))).current.actor;
    expect(both.roles).toEqual(["delegado", "arbitro"]);
  });

  it("en modo api no hay datos de demostración, ni ingreso por usuario, ni restablecer la demo", async () => {
    const result = await actorFor(dto(["admin"]));
    expect([result.current.teams, result.current.users]).toEqual([[], []]);
    expect(result.current.currentUser).toMatchObject({
      name: "Paula Méndez",
      email: "paula@liga.cl",
    });
    expect(result.current.currentUser).not.toHaveProperty("roles");
    expect(result.current.login("cualquiera")).toMatchObject({ ok: false });
    expect(result.current.resetDemo()).toMatchObject({ ok: false });
  });
});

describe("modo demo sin cambios", () => {
  it("sigue usando los usuarios de demostración y el ingreso por usuario", () => {
    const { result } = renderHook(() => useLeague(), {
      wrapper: ({ children }: { children: ReactNode }) =>
        createElement(AuthProvider, {
          mode: "demo",
          children: createElement(LeagueProvider, {
            repository: { ...localRepository, load: () => undefined, save: () => {} },
            children,
          }),
        }),
    });
    expect(result.current.users.length).toBeGreaterThan(0);
    const other = result.current.users.find(
      (u) => u.active && u.id !== result.current.currentUser?.id,
    )!;
    act(() => void result.current.login(other.id));
    expect(result.current.currentUser?.id).toBe(other.id);
  });
});

describe("pantalla de ingreso (modo api)", () => {
  const renderLogin = (api: ReturnType<typeof backend>) =>
    render(
      createElement(AuthProvider, {
        mode: "api",
        session: api.session,
        children: createElement(ApiLoginPage),
      }),
    );
  const fill = (email: string, password: string) => {
    fireEvent.change(screen.getByLabelText("Correo"), { target: { value: email } });
    fireEvent.change(screen.getByLabelText("Contraseña"), { target: { value: password } });
    fireEvent.click(screen.getByRole("button", { name: /Ingresar/ }));
  };

  it("ingresa con correo y contraseña y vuelve al panel", async () => {
    const api = backend();
    renderLogin(api);
    await screen.findByLabelText("Correo");
    fill("  paula@liga.cl ", "clave-segura-123");
    await waitFor(() => expect(navigate).toHaveBeenCalledWith({ to: "/" }));
    const login = api.fetchImpl.mock.calls.find((c) => String(c[0]).endsWith("/auth/login"))!;
    expect(JSON.parse(String((login[1] as RequestInit).body))).toEqual({
      email: "paula@liga.cl",
      password: "clave-segura-123",
    });
  });

  it("muestra el mensaje genérico del backend y limpia la contraseña", async () => {
    renderLogin(backend(undefined, { loginStatus: 401 }));
    await screen.findByLabelText("Correo");
    fill("x@y.cl", "mala");
    expect(await screen.findByRole("alert")).toHaveTextContent("Correo o contraseña incorrectos.");
    expect(screen.getByLabelText("Contraseña")).toHaveValue("");
    expect(navigate).not.toHaveBeenCalled();
  });

  it("valida campos vacíos sin llamar al backend", async () => {
    const api = backend();
    renderLogin(api);
    await screen.findByLabelText("Correo");
    const before = api.calls.length;
    fill("", "");
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Ingresa tu correo y tu contraseña.",
    );
    expect(api.calls.length).toBe(before);
  });

  it("traduce límite de solicitudes, errores del servidor y falta de conexión", async () => {
    const { ApiError } = await import("@/api/errors");
    expect(loginError(new ApiError({ title: "x", status: 429 }))).toBe(statusMessage[429]);
    expect(loginError(new ApiError({ title: "x", status: 503 }))).toBe(statusMessage[500]);
    expect(loginError(new TypeError("Failed to fetch"))).toContain("No se pudo conectar");
  });
});
