import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "./errors";
import { createHttpClient } from "./http";
import { API_PATH, DEFAULT_API_TARGET, devProxy } from "./dev-proxy";
import { createSession, CSRF_COOKIE, readCookie } from "./session";

type Call = { url: string; init: RequestInit };
const headersOf = (c: Call) => c.init.headers as Record<string, string>;
const json = (status: number, body?: unknown) =>
  new Response(body === undefined ? "" : JSON.stringify(body), { status });
const user = {
  id: "u1",
  name: "Ana",
  email: "ana@liga.cl",
  active: true,
  preferences: {},
  roles: ["admin"],
};
const session = (token: string) => ({ accessToken: token, expiresIn: 600, user });

/** Backend simulado: el token válido es el último emitido; refresh rota y exige CSRF. */
function fakeBackend(opts: { refreshOk?: boolean } = {}) {
  const calls: Call[] = [];
  let valid = "t0";
  let issued = 0;
  const fetchImpl = vi.fn(async (input: string | URL | Request, init?: RequestInit) => {
    const url = String(input);
    const call = { url, init: init ?? {} };
    calls.push(call);
    await Promise.resolve();
    const h = headersOf(call);
    if (url.endsWith("/auth/login")) return json(200, session(valid));
    if (url.endsWith("/auth/refresh")) {
      if (opts.refreshOk === false || h["X-CSRF-TOKEN"] !== "csrf-1")
        return json(401, { title: "Tu sesión expiró. Vuelve a ingresar.", status: 401 });
      valid = `t${++issued}`;
      return json(200, session(valid));
    }
    if (url.endsWith("/auth/logout")) return new Response(null, { status: 204 });
    return h["Authorization"] === `Bearer ${valid}` ? json(200, { ok: url }) : json(401);
  });
  return { calls, fetchImpl, expire: () => (valid = "otro") };
}

const cookies = () => `otra=1; ${CSRF_COOKIE}=csrf-1`;

afterEach(() => vi.restoreAllMocks());

describe("proxy de desarrollo", () => {
  it("por defecto envía /api/v1 al perfil https del backend local, sin cambiar el origen", () => {
    expect(devProxy({})).toEqual({
      [API_PATH]: { target: DEFAULT_API_TARGET, secure: false, changeOrigin: false },
    });
    expect(devProxy({ CANCHAPRO_API_PROXY: "http://127.0.0.1:5176" })[API_PATH]).toEqual({
      target: "http://127.0.0.1:5176",
      secure: false,
      changeOrigin: false,
    });
  });

  it("verifica el certificado fuera de localhost y rechaza destinos no válidos", () => {
    expect(devProxy({ CANCHAPRO_API_PROXY: "https://api.test" })[API_PATH]!.secure).toBe(true);
    for (const bad of [
      "no-es-url",
      "ftp://localhost",
      "https://localhost:7158/api",
      "https://localhost:7158?x=1",
    ])
      expect(() => devProxy({ CANCHAPRO_API_PROXY: bad }), bad).toThrow();
  });
});

describe("cookies", () => {
  it("lee la cookie CSRF entre otras y decodifica su valor", () => {
    expect(readCookie(CSRF_COOKIE, "a=1; canchapro_csrf=x%2By; b=2")).toBe("x+y");
    expect(readCookie(CSRF_COOKIE, "a=1")).toBeUndefined();
  });
});

describe("sesión", () => {
  it("rutas relativas bajo /api/v1, Bearer en memoria y credenciales incluidas", async () => {
    const api = fakeBackend();
    const setItem = vi.spyOn(Storage.prototype, "setItem");
    const s = createSession({ fetchImpl: api.fetchImpl, cookies });
    expect(await s.login("ana@liga.cl", "clave-segura-123")).toEqual(user);
    await s.http.request("GET", "/teams");
    const [login, teams] = api.calls;
    expect(login!.url).toBe("/api/v1/auth/login");
    expect(teams!.url).toBe("/api/v1/teams");
    expect(headersOf(teams!)["Authorization"]).toBe("Bearer t0");
    expect(api.calls.every((c) => c.init.credentials === "include")).toBe(true);
    // El token nunca se guarda en el almacenamiento del navegador.
    expect(setItem).not.toHaveBeenCalled();
    expect(JSON.stringify({ ...localStorage, ...sessionStorage })).not.toContain("t0");
  });

  it("varias respuestas 401 simultáneas comparten una sola renovación y se reintentan", async () => {
    const api = fakeBackend();
    const s = createSession({ fetchImpl: api.fetchImpl, cookies });
    await s.login("ana@liga.cl", "x");
    api.expire();
    const results = await Promise.all(
      ["/a", "/b", "/c", "/d"].map((p) => s.http.request("GET", p)),
    );
    expect(results).toHaveLength(4);
    const refreshes = api.calls.filter((c) => c.url.endsWith("/auth/refresh"));
    expect(refreshes).toHaveLength(1);
    expect(headersOf(refreshes[0]!)["X-CSRF-TOKEN"]).toBe("csrf-1");
    expect(refreshes[0]!.init.credentials).toBe("include");
    const retried = api.calls.filter(
      (c) => !c.url.includes("/auth/") && headersOf(c)["Authorization"] === "Bearer t1",
    );
    expect(retried).toHaveLength(4);
  });

  it("una renovación explícita simultánea con un 401 tampoco se duplica", async () => {
    const api = fakeBackend();
    const s = createSession({ fetchImpl: api.fetchImpl, cookies });
    await s.login("ana@liga.cl", "x");
    api.expire();
    await Promise.all([s.refresh(), s.http.request("GET", "/x"), s.refresh()]);
    expect(api.calls.filter((c) => c.url.endsWith("/auth/refresh"))).toHaveLength(1);
  });

  it("si la renovación falla, la petición termina en 401, se olvida la sesión y no hay ciclo", async () => {
    const api = fakeBackend({ refreshOk: false });
    const s = createSession({ fetchImpl: api.fetchImpl, cookies });
    const seen: unknown[] = [];
    s.subscribe((u) => seen.push(u));
    await s.login("ana@liga.cl", "x");
    api.expire();
    const err = await s.http.request("GET", "/x").catch((e: unknown) => e);
    expect(err).toBeInstanceOf(ApiError);
    expect((err as ApiError).isUnauthorized).toBe(true);
    expect(s.user).toBeUndefined();
    expect(seen).toEqual([user, undefined]);
    expect(api.calls.filter((c) => c.url.endsWith("/auth/refresh"))).toHaveLength(1);
  });

  it("sin cookie CSRF la renovación no envía la cabecera y el backend la rechaza", async () => {
    const api = fakeBackend();
    const s = createSession({ fetchImpl: api.fetchImpl, cookies: () => "" });
    expect(await s.refresh()).toBe(false);
    expect(headersOf(api.calls[0]!)["X-CSRF-TOKEN"]).toBeUndefined();
  });

  it("logout envía CSRF y la cookie, y olvida el token aunque el servidor falle", async () => {
    const api = fakeBackend();
    const s = createSession({ fetchImpl: api.fetchImpl, cookies });
    await s.login("ana@liga.cl", "x");
    await s.logout();
    const logout = api.calls.at(-1)!;
    expect(logout.url).toBe("/api/v1/auth/logout");
    expect(headersOf(logout)["X-CSRF-TOKEN"]).toBe("csrf-1");
    expect(logout.init.credentials).toBe("include");
    expect(s.user).toBeUndefined();

    const failing = createSession({
      fetchImpl: vi.fn(async () => {
        throw new TypeError("red caída");
      }),
      cookies,
    });
    await expect(failing.logout()).rejects.toThrow("red caída");
    expect(failing.user).toBeUndefined();
  });

  it("un 401 en el inicio de sesión no intenta renovar", async () => {
    const fetchImpl = vi.fn(async () =>
      json(401, { title: "Correo o contraseña incorrectos.", status: 401 }),
    );
    const s = createSession({ fetchImpl, cookies });
    const err = await s.login("x@y.cl", "mala").catch((e: unknown) => e);
    expect((err as ApiError).problem.title).toBe("Correo o contraseña incorrectos.");
    expect(fetchImpl).toHaveBeenCalledTimes(1);
  });

  it("acepta un origen explícito sin barra final", async () => {
    const fetchImpl = vi.fn(async () => json(200, {}));
    await createSession({ origin: "https://app.test/", fetchImpl, cookies }).http.request(
      "GET",
      "/teams",
    );
    expect(String((fetchImpl.mock.calls[0] as unknown[])[0])).toBe("https://app.test/api/v1/teams");
  });
});

describe("cliente HTTP", () => {
  it("If-Match, CSRF solo en escrituras y errores sin cuerpo", async () => {
    const calls: Call[] = [];
    const responses = [
      json(200, {}),
      new Response(null, { status: 204 }),
      new Response("<html>", { status: 502 }),
      json(429),
    ];
    const http = createHttpClient({
      baseUrl: API_PATH,
      getCsrfToken: () => "c",
      fetchImpl: vi.fn(async (input: string | URL | Request, init?: RequestInit) => {
        calls.push({ url: String(input), init: init ?? {} });
        return responses.shift()!;
      }),
    });
    await http.request("GET", "/teams");
    expect(headersOf(calls[0]!)["X-CSRF-TOKEN"]).toBeUndefined();
    await http.request("PUT", "/teams/1", { body: { name: "A" }, ifMatch: "AAAA" });
    expect(headersOf(calls[1]!)).toMatchObject({
      "X-CSRF-TOKEN": "c",
      "If-Match": '"AAAA"',
      "Content-Type": "application/json",
    });
    const bad = (await http.request("GET", "/x").catch((e: unknown) => e)) as ApiError;
    expect([bad.status, bad.problem.title]).toEqual([502, "Error inesperado."]);
    const limited = (await http.request("GET", "/x").catch((e: unknown) => e)) as ApiError;
    expect([limited.status, limited.problem.title]).toEqual([
      429,
      "Demasiadas solicitudes. Espera un momento.",
    ]);
  });

  it("una petición que recibió 401 después de otra renovación reintenta sin renovar de nuevo", async () => {
    let token = "viejo";
    const onUnauthorized = vi.fn(async () => true);
    let first = true;
    const http = createHttpClient({
      baseUrl: "",
      getAccessToken: () => token,
      onUnauthorized,
      fetchImpl: vi.fn(async (_i: string | URL | Request, init?: RequestInit) => {
        const auth = (init?.headers as Record<string, string>)["Authorization"];
        if (first) {
          first = false;
          token = "nuevo"; // otra petición renovó mientras esta esperaba
          return json(401);
        }
        return auth === "Bearer nuevo" ? json(200, { ok: 1 }) : json(401);
      }),
    });
    await expect(http.request("GET", "/x")).resolves.toEqual({ ok: 1 });
    expect(onUnauthorized).not.toHaveBeenCalled();
  });
});
