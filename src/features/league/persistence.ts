// Persistencia de DEMOSTRACIÓN en localStorage. Se sustituirá por la API REST implementando
// la misma interfaz `LeagueRepository`. Nunca se guardan contraseñas ni tokens: solo datos de la
// liga y el id del usuario de demostración elegido.
import {
  DEMO_START_USER,
  initialEvents,
  initialFines,
  initialMatches,
  initialPlayers,
  initialSanctions,
  initialSeasons,
  initialTeams,
  initialTournaments,
  initialUserRoles,
  initialUsers,
} from "./mock-data";
import type {
  Fine,
  Match,
  MatchEvent,
  Player,
  Sanction,
  Season,
  TeamRecord,
  Tournament,
  User,
  UserRole,
} from "./types";

export interface LeagueData {
  teams: TeamRecord[];
  players: Player[];
  seasons: Season[];
  tournaments: Tournament[];
  matches: Match[];
  events: MatchEvent[];
  sanctions: Sanction[];
  fines: Fine[];
  users: User[];
  userRoles: UserRole[];
  /** Usuario de demostración elegido (sin credenciales). */
  currentUserId?: string | undefined;
  /** Notificaciones leídas por usuario ("publico" = sin sesión). */
  notificationsRead: Record<string, string[]>;
}

export interface LeagueRepository {
  load(): LeagueData | undefined;
  save(data: LeagueData): void;
  clear(): void;
}

export const STORAGE_KEY = "canchapro.demo";
/** Subir al cambiar la forma de los datos: las versiones antiguas se descartan sin romper la app. */
export const DATA_VERSION = 1;

export const seedData = (): LeagueData => ({
  teams: initialTeams,
  players: initialPlayers,
  seasons: initialSeasons,
  tournaments: initialTournaments,
  matches: initialMatches,
  events: initialEvents,
  sanctions: initialSanctions,
  fines: initialFines,
  users: initialUsers,
  userRoles: initialUserRoles,
  currentUserId: DEMO_START_USER,
  notificationsRead: {},
});

const LISTS = [
  "teams",
  "players",
  "seasons",
  "tournaments",
  "matches",
  "events",
  "sanctions",
  "fines",
  "users",
] as const;

const isObj = (x: unknown): x is Record<string, unknown> => typeof x === "object" && x !== null;
const withIds = (x: unknown) =>
  Array.isArray(x) && x.every((i) => isObj(i) && typeof i["id"] === "string");

/** Valida el contenido guardado; cualquier dato inválido o de otra versión devuelve undefined. */
export function parseStored(raw: string | null): LeagueData | undefined {
  if (!raw) return undefined;
  try {
    const parsed: unknown = JSON.parse(raw);
    if (!isObj(parsed) || parsed["version"] !== DATA_VERSION || !isObj(parsed["data"]))
      return undefined;
    const d = parsed["data"];
    if (!LISTS.every((k) => withIds(d[k]))) return undefined;
    if (
      !Array.isArray(d["userRoles"]) ||
      !d["userRoles"].every((r) => isObj(r) && typeof r["userId"] === "string")
    )
      return undefined;
    const users = d["users"] as User[];
    const currentUserId =
      typeof d["currentUserId"] === "string" && users.some((u) => u.id === d["currentUserId"])
        ? d["currentUserId"]
        : undefined;
    const read = isObj(d["notificationsRead"]) ? d["notificationsRead"] : {};
    const notificationsRead: Record<string, string[]> = {};
    for (const [k, v] of Object.entries(read))
      if (Array.isArray(v)) notificationsRead[k] = v.filter((x) => typeof x === "string");
    return { ...(d as unknown as LeagueData), currentUserId, notificationsRead };
  } catch {
    return undefined;
  }
}

export const emptyData = (): LeagueData => ({
  teams: [],
  players: [],
  seasons: [],
  tournaments: [],
  matches: [],
  events: [],
  sanctions: [],
  fines: [],
  users: [],
  userRoles: [],
  notificationsRead: {},
});

/** Liga vacía y sin persistencia (modo api mientras los módulos no lean del backend). */
export const emptyRepository: LeagueRepository = {
  load: emptyData,
  save: () => {},
  clear: () => {},
};

export const localRepository: LeagueRepository = {
  load() {
    try {
      const data = parseStored(localStorage.getItem(STORAGE_KEY));
      if (!data) localStorage.removeItem(STORAGE_KEY);
      return data;
    } catch {
      return undefined;
    }
  },
  save(data) {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify({ version: DATA_VERSION, data }));
    } catch {
      // Cuota llena o almacenamiento bloqueado: la demo sigue funcionando en memoria.
    }
  },
  clear() {
    try {
      localStorage.removeItem(STORAGE_KEY);
    } catch {
      /* sin almacenamiento disponible */
    }
  },
};
