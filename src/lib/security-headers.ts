// Cabeceras de seguridad de las páginas SSR. En Netlify, las de netlify.toml solo llegan a los archivos
// estáticos: las páginas las debe enviar la función.

/** El editor de Lovable muestra la aplicación dentro de un marco. */
const LOVABLE_PREVIEW = /(^|\.)(lovableproject\.com|lovable\.app|lovable\.dev)$/;

const originOf = (url: string | undefined) => {
  try {
    return url ? new URL(url).origin : undefined;
  } catch {
    return undefined; // ruta relativa: mismo origen
  }
};

export interface SecurityOptions {
  /** Servidor de desarrollo: la recarga en caliente usa WebSocket. */
  dev: boolean;
  /** Backend en otro origen, si lo hay. */
  apiUrl?: string | undefined;
}

export function securityHeaders(requestUrl: string, { dev, apiUrl }: SecurityOptions) {
  const framed = LOVABLE_PREVIEW.test(new URL(requestUrl).hostname);
  const connect = ["'self'", originOf(apiUrl), ...(dev ? ["ws:", "wss:"] : [])];
  const csp = [
    "default-src 'self'",
    // 'unsafe-inline': TanStack Start inserta en la página los scripts de hidratación.
    "script-src 'self' 'unsafe-inline'",
    "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
    "font-src 'self' https://fonts.gstatic.com",
    "img-src 'self' data: blob:",
    `connect-src ${connect.filter(Boolean).join(" ")}`,
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    ...(framed ? [] : ["frame-ancestors 'none'"]),
  ].join("; ");
  return {
    "Content-Security-Policy": csp,
    ...(framed ? {} : { "X-Frame-Options": "DENY" }),
    "X-Content-Type-Options": "nosniff",
    "Referrer-Policy": "strict-origin-when-cross-origin",
    "Permissions-Policy": "camera=(), microphone=(), geolocation=()",
  };
}

export function withSecurityHeaders(
  response: Response,
  requestUrl: string,
  options: SecurityOptions,
): Response {
  const headers = new Headers(response.headers);
  for (const [name, value] of Object.entries(securityHeaders(requestUrl, options)))
    headers.set(name, value);
  return new Response(response.body, {
    status: response.status,
    statusText: response.statusText,
    headers,
  });
}
