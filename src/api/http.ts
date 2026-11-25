// Cliente HTTP para la futura API REST (ASP.NET Core). NO se usa en modo demo.
// Sesión prevista: access token JWT solo en memoria (getAccessToken) y refresh token en cookie
// HttpOnly + Secure + SameSite, que envía el navegador (credentials: "include"). Las peticiones que
// cambian datos llevan la cabecera anti-CSRF que entregue el backend.
import { ApiError, fallbackProblem, type ProblemDetails } from "./errors";

export type HttpMethod = "GET" | "POST" | "PUT" | "PATCH" | "DELETE";
export type Query = Record<string, string | number | boolean | undefined>;

export interface HttpClientOptions {
  baseUrl: string;
  /** Token de acceso en memoria (nunca en localStorage). */
  getAccessToken?: () => string | undefined;
  /** Token anti-CSRF (p. ej. leído de una cookie no HttpOnly que fija el backend). */
  getCsrfToken?: () => string | undefined;
  /** Se llama ante un 401 para intentar renovar la sesión; devuelve true si se renovó. */
  onUnauthorized?: () => Promise<boolean>;
  fetchImpl?: typeof fetch;
}

export interface HttpClient {
  request<T>(
    method: HttpMethod,
    path: string,
    opts?: { query?: Query; body?: unknown },
  ): Promise<T>;
}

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
  const send = async (method: HttpMethod, url: string, body: unknown) => {
    const headers: Record<string, string> = { Accept: "application/json" };
    const token = options.getAccessToken?.();
    if (token) headers["Authorization"] = `Bearer ${token}`;
    if (method !== "GET") {
      const csrf = options.getCsrfToken?.();
      if (csrf) headers["X-CSRF-TOKEN"] = csrf;
    }
    if (body !== undefined) headers["Content-Type"] = "application/json";
    return doFetch(url, {
      method,
      headers,
      credentials: "include",
      ...(body !== undefined ? { body: JSON.stringify(body) } : {}),
    });
  };

  return {
    async request<T>(
      method: HttpMethod,
      path: string,
      opts: { query?: Query; body?: unknown } = {},
    ) {
      const url = `${options.baseUrl}${path}${buildQuery(opts.query)}`;
      let res = await send(method, url, opts.body);
      if (res.status === 401 && options.onUnauthorized && (await options.onUnauthorized()))
        res = await send(method, url, opts.body);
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
