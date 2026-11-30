// Escrituras de la liga. El backend rechaza campos desconocidos: cada petición envía solo los del contrato.
import type { MatchInput } from "@/features/league/store";
import type { EventInput } from "@/features/league/match-rules";
import type {
  Match,
  MatchStatus,
  Player,
  Season,
  TeamInput,
  Tournament,
  TournamentStatus,
} from "@/features/league/types";
import type {
  GenerateResponse,
  MatchDto,
  MatchEventDto,
  PagedResult,
  PlayerDto,
  SeasonDto,
  TeamDto,
  TournamentDto,
} from "./contracts";
import { buildPath, type HttpClient, type HttpMethod } from "./http";
import { MAX_PAGE_SIZE } from "./league-reads";

const MAX_PAGES = 100;

/** Sin valor ("" o NaN) se omite: el servidor responde entonces con el error del campo. */
const clean = (o: object) =>
  Object.fromEntries(
    Object.entries(o).filter(([, v]) => v !== "" && v !== undefined && !Number.isNaN(v)),
  );
const pick = <T extends object, K extends keyof T>(o: T, keys: readonly K[]) =>
  clean(Object.fromEntries(keys.map((k) => [k, o[k]])));

const teamBody = (t: TeamInput) =>
  pick(t, ["name", "coach", "description", "color", "crestUrl", "status"]);
const playerBody = (p: Omit<Player, "id">) =>
  pick(p, [
    "firstName",
    "lastName",
    "teamId",
    "position",
    "number",
    "birthDate",
    "nationality",
    "photoUrl",
    "status",
  ]);
const seasonBody = (s: Omit<Season, "id">) => pick(s, ["name", "startDate", "endDate", "status"]);
const tournamentBody = (t: Omit<Tournament, "id">) => ({
  ...pick(t, ["name", "description", "seasonId", "format", "startDate", "endDate"]),
  ...(t.format === "grupos" ? pick(t, ["groupCount", "qualifiersPerGroup"]) : {}),
});
const matchBody = (m: MatchInput) => ({
  ...pick(m, [
    "tournamentId",
    "stage",
    "round",
    "homeId",
    "awayId",
    "date",
    "time",
    "venue",
    "refereeId",
  ]),
  ...(m.stage === "grupo" ? pick(m, ["group"]) : {}),
});
const eventBody = (e: EventInput) => ({
  ...pick(e, ["type", "minute", "teamId", "playerId"]),
  ...(e.type === "gol" ? pick(e, ["assistPlayerId"]) : {}),
  ...(e.type === "sustitucion" ? pick(e, ["playerInId"]) : {}),
});

export async function fetchAllMatches(http: HttpClient) {
  const items: MatchDto[] = [];
  for (let page = 1; page <= MAX_PAGES; page++) {
    const r = await http.request<PagedResult<MatchDto>>("GET", "/matches", {
      query: { page, pageSize: MAX_PAGE_SIZE, sort: "date" },
    });
    items.push(...r.items);
    if (r.items.length === 0 || items.length >= r.total) break;
  }
  return items;
}

export const fetchMatchEvents = (http: HttpClient, matchId: string) =>
  http.request<MatchEventDto[]>("GET", buildPath("/matches/:matchId/events", { matchId }));

/** Operaciones de escritura; `version` viaja en If-Match para no pisar cambios de otra sesión. */
export function leagueWrites(http: HttpClient) {
  const send = <T>(
    method: HttpMethod,
    template: string,
    params: Record<string, string> = {},
    body?: unknown,
    version?: string,
  ) =>
    http.request<T>(method, buildPath(template, params), {
      ...(body !== undefined ? { body } : {}),
      ...(version ? { ifMatch: version } : {}),
    });
  return {
    createTeam: (t: TeamInput) => send<TeamDto>("POST", "/teams", {}, teamBody(t)),
    updateTeam: (id: string, t: TeamInput, version?: string) =>
      send<TeamDto>("PUT", "/teams/:id", { id }, teamBody(t), version),
    deleteTeam: (id: string) => send<void>("DELETE", "/teams/:id", { id }),

    createPlayer: (p: Omit<Player, "id">) => send<PlayerDto>("POST", "/players", {}, playerBody(p)),
    updatePlayer: (id: string, p: Omit<Player, "id">, version?: string) =>
      send<PlayerDto>("PUT", "/players/:id", { id }, playerBody(p), version),
    deletePlayer: (id: string) => send<void>("DELETE", "/players/:id", { id }),

    createSeason: (s: Omit<Season, "id">) => send<SeasonDto>("POST", "/seasons", {}, seasonBody(s)),
    updateSeason: (id: string, s: Omit<Season, "id">, version?: string) =>
      send<SeasonDto>("PUT", "/seasons/:id", { id }, seasonBody(s), version),
    deleteSeason: (id: string) => send<void>("DELETE", "/seasons/:id", { id }),

    createTournament: (t: Omit<Tournament, "id">) =>
      send<TournamentDto>("POST", "/tournaments", {}, tournamentBody(t)),
    updateTournament: (id: string, t: Omit<Tournament, "id">, version?: string) =>
      send<TournamentDto>("PUT", "/tournaments/:id", { id }, tournamentBody(t), version),
    deleteTournament: (id: string) => send<void>("DELETE", "/tournaments/:id", { id }),
    tournamentStatus: (id: string, status: TournamentStatus, version?: string) =>
      send<TournamentDto>("PATCH", "/tournaments/:id/status", { id }, { status }, version),
    enroll: (id: string, teamId: string) =>
      send<TournamentDto>("POST", "/tournaments/:id/teams", { id }, { teamId }),
    withdraw: (id: string, teamId: string) =>
      send<TournamentDto>("DELETE", "/tournaments/:id/teams/:teamId", { id, teamId }),
    groups: (id: string, groups: string[][], version?: string) =>
      send<TournamentDto>("PUT", "/tournaments/:id/groups", { id }, { groups }, version),
    schedule: (id: string) => send<GenerateResponse>("POST", "/tournaments/:id/schedule", { id }),
    nextRound: (id: string) =>
      send<GenerateResponse>("POST", "/tournaments/:id/next-round", { id }),

    createMatch: (m: MatchInput) => send<MatchDto>("POST", "/matches", {}, matchBody(m)),
    updateMatch: (id: string, m: MatchInput, version?: string) =>
      send<MatchDto>("PUT", "/matches/:id", { id }, matchBody(m), version),
    deleteMatch: (id: string) => send<void>("DELETE", "/matches/:id", { id }),
    matchStatus: (id: string, status: MatchStatus, version?: string) =>
      send<MatchDto>("PATCH", "/matches/:id/status", { id }, { status }, version),
    squad: (id: string, side: "home" | "away", playerIds: Match["homeSquad"]) =>
      send<MatchDto>("PUT", "/matches/:id/squads", { id }, { side, playerIds }),
    addEvent: (id: string, e: EventInput) =>
      send<MatchEventDto>("POST", "/matches/:id/events", { id }, eventBody(e)),
    removeEvent: (id: string, eventId: string) =>
      send<MatchDto>("DELETE", "/matches/:id/events/:eventId", { id, eventId }),
    notes: (id: string, notes: string) =>
      send<MatchDto>("PUT", "/matches/:id/notes", { id }, { notes }),
    penalties: (id: string, home: number, away: number) =>
      send<MatchDto>("PUT", "/matches/:id/penalties", { id }, { home, away }),
  };
}
