// Punto único de acceso a datos. La interfaz (LeagueProvider) no conoce la implementación demo:
// recibe un `LeagueRepository` desde aquí. Cambiar a la API = implementar esa interfaz (y migrar
// las acciones del store a llamadas REST según endpoints.ts), sin tocar las pantallas.
import {
  emptyRepository,
  localRepository,
  type LeagueRepository,
} from "@/features/league/persistence";
import { apiConfig, type ApiConfig } from "./config";

/**
 * Elige la implementación según la configuración. En modo "api" la sesión ya es la real del backend
 * (features/auth), pero los datos de la liga todavía no se leen de la API: se parte de una liga vacía
 * en memoria, sin datos de demostración ni persistencia en el navegador, hasta integrar cada módulo.
 */
export function createLeagueRepository(config: ApiConfig = apiConfig): LeagueRepository {
  return config.dataSource === "demo" ? localRepository : emptyRepository;
}

export const leagueRepository: LeagueRepository = createLeagueRepository();

export type { LeagueRepository, LeagueData } from "@/features/league/persistence";
export { apiConfig } from "./config";
