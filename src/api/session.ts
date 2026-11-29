// Sesión con el backend. El access token vive solo en memoria de esta instancia (nunca en
// localStorage ni sessionStorage): al recargar la página se recupera con la cookie de refresh.
// Cookies reales del backend (AuthEndpoints.cs):
//   - "__Secure-canchapro_rt": refresh token, HttpOnly, Secure, SameSite=Strict, Path=/api/v1/auth.
//   - "canchapro_csrf": token anti-CSRF legible por el frontend, Secure, SameSite=Strict, Path=/.
// Refresh y logout exigen la cabecera X-CSRF-TOKEN con el valor de esa cookie (doble envío).
import type { SessionResponse, UserDto } from "./contracts";
import { createHttpClient, type HttpClient } from "./http";
import { API_PATH } from "./dev-proxy";

export const CSRF_COOKIE = "canchapro_csrf";

/** Valor de una cookie legible desde el documento (la de refresh es HttpOnly y no aparece). */
export function readCookie(name: string, cookies: string): string | undefined {
  for (const part of cookies.split(";")) {
    const [key, ...rest] = part.trim().split("=");
    if (key === name) return decodeURIComponent(rest.join("="));
  }
  return undefined;
}

export interface SessionOptions {
  /** Origen del backend; vacío = mismo origen (proxy de desarrollo o el mismo dominio en producción). */
  origin?: string;
  fetchImpl?: typeof fetch;
  /** Lectura de document.cookie (inyectable en pruebas). */
  cookies?: () => string;
}

export interface Session {
  readonly http: HttpClient;
  readonly user: UserDto | undefined;
  login(email: string, password: string): Promise<UserDto>;
  /** Renueva el access token con la cookie; false si no hay sesión vigente. */
  refresh(): Promise<boolean>;
  /** Cierra la sesión en el servidor y siempre olvida el token local. */
  logout(): Promise<void>;
  subscribe(listener: (user: UserDto | undefined) => void): () => void;
}

export function createSession(options: SessionOptions = {}): Session {
  let accessToken: string | undefined;
  let user: UserDto | undefined;
  const listeners = new Set<(user: UserDto | undefined) => void>();
  const cookies =
    options.cookies ?? (() => (typeof document === "undefined" ? "" : document.cookie));
  const csrf = () => readCookie(CSRF_COOKIE, cookies());

  const set = (next: SessionResponse | undefined) => {
    accessToken = next?.accessToken;
    user = next?.user;
    for (const l of listeners) l(user);
  };

  const http: HttpClient = createHttpClient({
    baseUrl: `${(options.origin ?? "").replace(/\/+$/, "")}${API_PATH}`,
    getAccessToken: () => accessToken,
    getCsrfToken: csrf,
    onUnauthorized: () => refresh(),
    ...(options.fetchImpl ? { fetchImpl: options.fetchImpl } : {}),
  });

  // Una sola renovación a la vez: dos con el mismo refresh token se tomarían como reutilización
  // y el backend revocaría toda la sesión.
  let refreshing: Promise<boolean> | undefined;
  const refresh = (): Promise<boolean> => {
    refreshing ??= http
      .request<SessionResponse>("POST", "/auth/refresh")
      .then((next) => {
        set(next);
        return true;
      })
      .catch(() => {
        set(undefined);
        return false;
      })
      .finally(() => {
        refreshing = undefined;
      });
    return refreshing;
  };

  return {
    http,
    get user() {
      return user;
    },
    async login(email, password) {
      const session = await http.request<SessionResponse>("POST", "/auth/login", {
        body: { email, password },
      });
      set(session);
      return session.user;
    },
    refresh,
    async logout() {
      try {
        await http.request("POST", "/auth/logout");
      } finally {
        set(undefined);
      }
    },
    subscribe(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
  };
}
