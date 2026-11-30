// Claves de TanStack Query para el modo API (ya instalado y con QueryClient por petición en router.tsx).
// En modo demo los datos viven en el store y no se usan consultas: estas claves dejan definido
// cómo se cachearán e invalidarán las lecturas cuando exista el backend.
//   Regla: cada mutación invalida la clave de su módulo y las derivadas que afecta
//   (p. ej. un evento invalida matches.detail, standings, stats y sanctions).
import type {
  MatchQuery,
  PlayerQuery,
  SanctionQuery,
  StatsQuery,
  TournamentQuery,
} from "./contracts";

export const queryKeys = {
  me: ["me"] as const,
  notifications: (viewer = "publico") => ["me", "notifications", viewer] as const,
  dashboard: (viewer = "publico") => ["dashboard", "summary", viewer] as const,
  teams: { all: ["teams"] as const, detail: (id: string) => ["teams", id] as const },
  // `viewer` (id del usuario o "publico") separa la caché de lo que depende de la sesión:
  // birthDate de jugadores y torneos en borrador.
  players: {
    all: ["players"] as const,
    list: (q: PlayerQuery, viewer = "publico") => ["players", "list", q, viewer] as const,
    detail: (id: string) => ["players", id] as const,
  },
  seasons: { all: ["seasons"] as const },
  tournaments: {
    all: ["tournaments"] as const,
    list: (q: TournamentQuery, viewer = "publico") => ["tournaments", "list", q, viewer] as const,
    detail: (id: string) => ["tournaments", id] as const,
    // La tabla de un borrador solo la ve quien puede ver borradores.
    standings: (id: string, viewer = "publico") =>
      ["tournaments", id, "standings", viewer] as const,
  },
  matches: {
    all: ["matches"] as const,
    list: (q: MatchQuery, viewer = "publico") => ["matches", "list", q, viewer] as const,
    detail: (id: string) => ["matches", id] as const,
    events: (id: string, viewer = "publico") => ["matches", id, "events", viewer] as const,
  },
  stats: {
    players: (q: StatsQuery, viewer = "publico") => ["stats", "players", q, viewer] as const,
    teams: (q: StatsQuery, viewer = "publico") => ["stats", "teams", q, viewer] as const,
  },
  sanctions: {
    all: ["sanctions"] as const,
    list: (q: SanctionQuery, viewer = "publico") => ["sanctions", "list", q, viewer] as const,
  },
  // Multas: privadas; cada sesión ve las suyas.
  fines: { all: ["fines"] as const, list: (viewer: string) => ["fines", "list", viewer] as const },
  users: {
    all: ["users"] as const,
    referees: (viewer: string) => ["users", "referees", viewer] as const,
  },
} as const;
