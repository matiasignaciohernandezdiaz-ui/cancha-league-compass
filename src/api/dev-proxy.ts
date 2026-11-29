// Proxy de desarrollo de mismo origen: el navegador habla solo con el servidor de Vite y este reenvía
// /api/v1 al backend local. Así las cookies de sesión (refresh en /api/v1/auth, CSRF en /) quedan en el
// mismo origen que la página y el frontend puede leer la cookie CSRF.
// El destino se configura con CANCHAPRO_API_PROXY (sin prefijo VITE_: no llega al navegador).

/** Perfil "https" de launchSettings.json del backend. */
export const DEFAULT_API_TARGET = "https://localhost:7158";
export const API_PATH = "/api/v1";

export interface DevProxyRule {
  target: string;
  /** false solo para localhost: el certificado de desarrollo de ASP.NET Core no es de confianza para Node. */
  secure: boolean;
  /** Se conserva el Host original (AllowedHosts de desarrollo y cookies sin Domain). */
  changeOrigin: false;
}

const LOCAL_HOSTS = new Set(["localhost", "127.0.0.1", "[::1]"]);

export function devProxy(env: Record<string, string | undefined>): Record<string, DevProxyRule> {
  const raw = env["CANCHAPRO_API_PROXY"]?.trim() || DEFAULT_API_TARGET;
  let url: URL;
  try {
    url = new URL(raw);
  } catch {
    throw new Error(`CANCHAPRO_API_PROXY no es una URL válida: "${raw}".`);
  }
  if (url.protocol !== "https:" && url.protocol !== "http:")
    throw new Error("CANCHAPRO_API_PROXY debe usar http o https.");
  if (url.pathname !== "/" || url.search || url.hash)
    throw new Error(
      "CANCHAPRO_API_PROXY debe ser solo el origen del backend (sin ruta, consulta ni fragmento).",
    );
  const local = LOCAL_HOSTS.has(url.hostname);
  return { [API_PATH]: { target: url.origin, secure: !local, changeOrigin: false } };
}
