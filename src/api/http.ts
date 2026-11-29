// Cliente HTTP para la API REST (ASP.NET Core). NO se usa en modo demo.
// Sesión: access token JWT solo en memoria (getAccessToken) y refresh token en cookie HttpOnly que el
// navegador envía solo a /api/v1/auth (credentials: "include"). Las escrituras llevan X-CSRF-TOKEN con el
// valor de la cookie CSRF; el backend lo exige en refresh y logout y lo ignora en el resto.
import { ApiError, fallbackProblem, type ProblemDetails } from "./errors";

export type HttpMethod = "GET" | "POST" | "PUT" | "PATCH" | "DELETE";
export type Query = Record<string, string | number | boolean | undefined>;

export interface HttpClientOptions {
  /** Base de las rutas: "/api/v1" con el proxy de mismo origen. */
  baseUrl: string;
  /** Token de acceso en memoria (nunca en localStorage ni sessionStorage). */
  getAccessToken?: () => string | undefined;
  /** Token anti-CSRF (cookie no HttpOnly que fija el backend). */
  getCsrfToken?: () => string | undefined;
  /** Se llama ante un 401 para renovar la sesión; devuelve true si se renovó. */
  onUnauthorized?: () => Promise<boolean>;
  fetchImpl?: typeof fetch;
}

export interface RequestOptions {
  query?: Query;
  body?: unknown;
  /** Cabecera If-Match (versión recibida) para la concurrencia optimista. */
  ifMatch?: string;
}

export interface HttpClient {
  request<T>(method: HttpMethod, path: string, opts?: RequestOptions): Promise<T>;
}

/** Rutas de sesión: un 401 en ellas es la respuesta final (renovar ahí provocaría un ciclo). */
const SESSION_PATHS = /^\/auth\/(login|refresh|logout|invitations\/)/;

/** Sustituye ":param" en la ruta y codifica cada valor. */
export function buildPath(template: string, params: Record<string, string> = {}): string {
  return template.replace(/:(\w+)/g, (_, k: string) => {
    const v = params[k];
    if (v === undefined) throw new Error(`Falta el parámetro "${k}" para ${template}`);
    return encodeURIComponent(v);
  });
}

export function buildQuery(query: Query = {}): string {
  const p = new URLSearchParams();
  for (const [k, v] of Object.entries(query)) if (v !== undefined && v !== "") p.set(k, String(v));
  const s = p.toString();
  return s ? `?${s}` : "";
}

export function createHttpClient(options: HttpClientOptions): HttpClient {
  const doFetch = options.fetchImpl ?? fetch;
  // Varias peticiones con 401 a la vez comparten una sola renovación.
  let renewing: Promise<boolean> | undefined;
  const renew = () => {
    renewing ??= (options.onUnauthorized?.() ?? Promise.resolve(false))
      .catch(() => false)
      .finally(() => {
        renewing = undefined;
      });
    return renewing;
  };

  const send = (method: HttpMethod, url: string, opts: RequestOptions) => {
    const headers: Record<string, string> = { Accept: "application/json" };
    const token = options.getAccessToken?.();
    if (token) headers["Authorization"] = `Bearer ${token}`;
    if (method !== "GET") {
      const csrf = options.getCsrfToken?.();
      if (csrf) headers["X-CSRF-TOKEN"] = csrf;
    }
    if (opts.ifMatch) headers["If-Match"] = `"${opts.ifMatch}"`;
    if (opts.body !== undefined) headers["Content-Type"] = "application/json";
    return doFetch(url, {
      method,
      headers,
      credentials: "include",
      ...(opts.body !== undefined ? { body: JSON.stringify(opts.body) } : {}),
    });
  };

  return {
    async request<T>(method: HttpMethod, path: string, opts: RequestOptions = {}) {
      const url = `${options.baseUrl}${path}${buildQuery(opts.query)}`;
      const sentWith = options.getAccessToken?.();
      let res = await send(method, url, opts);
      if (res.status === 401 && options.onUnauthorized && !SESSION_PATHS.test(path)) {
        // Si otra petición ya renovó la sesión mientras esta esperaba, basta con reintentar.
        const renewed = options.getAccessToken?.() !== sentWith || (await renew());
        if (renewed) res = await send(method, url, opts);
      }
      if (res.status === 204) return undefined as T;
      const text = await res.text();
      const data: unknown = text ? safeJson(text) : undefined;
      if (!res.ok) {
        const problem =
          data && typeof data === "object" && "status" in data
            ? (data as ProblemDetails)
            : fallbackProblem(res.status);
        throw new ApiError({ ...problem, status: res.status });
      }
      return data as T;
    },
  };
}

function safeJson(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    return undefined;
  }
}
