// Punto único de acceso a datos. La interfaz (LeagueProvider) no conoce la implementación demo:
// recibe un `LeagueRepository` desde aquí. Cambiar a la API = implementar esa interfaz (y migrar
// las acciones del store a llamadas REST según endpoints.ts), sin tocar las pantallas.
import { localRepository, type LeagueRepository } from "@/features/league/persistence";
import { apiConfig, type ApiConfig } from "./config";

export class DataSourceUnavailableError extends Error {
  constructor(source: string) {
    super(
      `La fuente de datos "${source}" aún no está disponible: el backend ASP.NET Core no existe todavía. ` +
        `Usa VITE_DATA_SOURCE=demo.`,
    );
    this.name = "DataSourceUnavailableError";
  }
}

/** Elige la implementación según la configuración. "api" se habilitará con el backend real. */
export function createLeagueRepository(config: ApiConfig = apiConfig): LeagueRepository {
  if (config.dataSource === "demo") return localRepository;
  // No se simula un servidor: fallar de forma explícita evita creer que hay backend.
  throw new DataSourceUnavailableError(config.dataSource);
}

export const leagueRepository: LeagueRepository = createLeagueRepository();

export type { LeagueRepository, LeagueData } from "@/features/league/persistence";
export { apiConfig } from "./config";
