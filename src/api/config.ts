// Configuración de la fuente de datos. Se elige con variables de entorno de Vite (sin secretos):
//   VITE_DATA_SOURCE = "demo" (por defecto) | "api"
//   VITE_API_URL     = URL base del backend ASP.NET Core, p. ej. "https://localhost:7001"
// Nunca poner claves ni tokens en estas variables: todo lo que empieza por VITE_ llega al navegador.

export type DataSource = "demo" | "api";

export interface ApiConfig {
  dataSource: DataSource;
  /** URL base del backend (sin barra final). Solo se usa con dataSource "api". */
  baseUrl: string;
}

export function readApiConfig(env: Record<string, unknown> = import.meta.env): ApiConfig {
  const source = env["VITE_DATA_SOURCE"] === "api" ? "api" : "demo";
  const url = typeof env["VITE_API_URL"] === "string" ? env["VITE_API_URL"] : "";
  return { dataSource: source, baseUrl: url.replace(/\/+$/, "") };
}

export const apiConfig = readApiConfig();
