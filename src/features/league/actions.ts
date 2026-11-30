// Acciones de la liga con doble destino: en modo demo delegan en el store; en modo api escriben en el
// backend y vuelven a leer lo afectado. Nunca modifican el estado local sin confirmación del servidor.
import { useRef } from "react";
import { useQueryClient, type QueryKey } from "@tanstack/react-query";
import { toast } from "sonner";
import { ApiError, statusMessage, toFieldErrors } from "@/api/errors";
import { toMatch } from "@/api/derived-reads";
import { toPlayer, toSeason, toTeam, toTournament } from "@/api/league-reads";
import { leagueWrites } from "@/api/league-writes";
import { useAuth } from "@/features/auth/auth-state";
import type { EventInput } from "./match-rules";
import { errorText } from "./remote-status";
import { useLeague, type MatchInput } from "./store";
import type {
  Match,
  MatchStatus,
  Player,
  Season,
  TeamInput,
  TeamRecord,
  Tournament,
  TournamentStatus,
} from "./types";

type Fields<T> = Partial<Record<keyof T, string>>;
/** `message`: motivo general (regla, conflicto, conexión) cuando no es un error de campo. */
type Saved<T> = { ok: true; item: T } | { ok: false; errors: Fields<T>; message?: string };
type Done = { ok: true } | { ok: false; error: string };
type Generated = { ok: true; count: number } | { ok: false; error: string };
type EventSaved = { ok: true } | { ok: false; errors: Fields<EventInput>; message?: string };

const BUSY = "Espera a que termine la operación anterior.";

/** Motivo para la persona: el del servidor en reglas y conflictos; genérico en el resto. */
export function writeError(e: unknown): string {
  if (e instanceof ApiError && [403, 404, 409, 422].includes(e.status))
    return e.problem.title || statusMessage[e.status]!;
  if (e instanceof ApiError && e.problem.errors) {
    const first = Object.values(e.problem.errors)[0]?.[0];
    if (first) return first;
  }
  return errorText(e);
}

type Area = "teams" | "players" | "seasons" | "tournaments" | "matches";
/** Los datos calculados (tabla, estadísticas, panel) se invalidan con cualquier escritura. */
const derived = (k: QueryKey) =>
  ["stats", "dashboard", "sanctions", "fines"].includes(String(k[0])) ||
  (k[0] === "tournaments" && k[2] === "standings");

export function useActions() {
  const auth = useAuth();
  const league = useLeague();
  const client = useQueryClient();
  const pending = useRef(false);
  const http = auth.mode === "api" ? auth.http : undefined;

  const refresh = (areas: Area[]) =>
    client.invalidateQueries({
      predicate: ({ queryKey: k }) =>
        derived(k) || (areas.includes(k[0] as Area) && k[2] !== "standings"),
    });
  /** Ejecuta una escritura a la vez y relee lo afectado, también si falla (versión desactualizada). */
  async function run<T>(
    areas: Area[],
    write: (w: ReturnType<typeof leagueWrites>) => Promise<T>,
  ): Promise<{ ok: true; value: T } | { ok: false; error: unknown }> {
    if (pending.current) return { ok: false, error: BUSY };
    pending.current = true;
    try {
      const value = await write(leagueWrites(http!));
      await refresh(areas);
      return { ok: true, value };
    } catch (error) {
      await refresh(areas);
      return { ok: false, error };
    } finally {
      pending.current = false;
    }
  }
  const reason = (e: unknown) => (e === BUSY ? BUSY : writeError(e));
  async function saved<D, T>(
    areas: Area[],
    write: (w: ReturnType<typeof leagueWrites>) => Promise<D>,
    map: (d: D) => T,
  ): Promise<Saved<T>> {
    const r = await run(areas, write);
    if (r.ok) return { ok: true, item: map(r.value) };
    if (r.error instanceof ApiError && r.error.isValidation) {
      const errors = toFieldErrors<T>(r.error.problem);
      // Las imágenes no muestran su error junto al campo: va en el aviso.
      const { crestUrl, photoUrl } = errors as { crestUrl?: string; photoUrl?: string };
      const message = crestUrl ?? photoUrl;
      return { ok: false, errors, ...(message ? { message } : {}) };
    }
    return { ok: false, errors: {}, message: reason(r.error) };
  }
  async function done(
    areas: Area[],
    write: (w: ReturnType<typeof leagueWrites>) => Promise<unknown>,
  ): Promise<Done> {
    const r = await run(areas, write);
    return r.ok ? { ok: true } : { ok: false, error: reason(r.error) };
  }
  const versionOf = (list: { id: string }[], id: string) =>
    (list.find((x) => x.id === id) as { version?: string } | undefined)?.version;

  return {
    createTeam: async (t: TeamInput): Promise<Saved<TeamRecord>> =>
      http ? saved(["teams"], (w) => w.createTeam(t), toTeam) : league.createTeam(t),
    updateTeam: async (id: string, t: TeamInput): Promise<Saved<TeamRecord>> =>
      http
        ? saved(["teams"], (w) => w.updateTeam(id, t, versionOf(league.teams, id)), toTeam)
        : league.updateTeam(id, t),
    deleteTeam: async (id: string): Promise<Done> =>
      http
        ? done(["teams", "players", "tournaments", "matches"], (w) => w.deleteTeam(id))
        : league.deleteTeam(id),

    savePlayer: async (p: Omit<Player, "id">, id?: string): Promise<Saved<Player>> =>
      http
        ? saved(
            ["players"],
            (w) => (id ? w.updatePlayer(id, p, versionOf(league.players, id)) : w.createPlayer(p)),
            toPlayer,
          )
        : league.savePlayer(p, id),
    deletePlayer: async (id: string): Promise<Done> =>
      http ? done(["players"], (w) => w.deletePlayer(id)) : league.deletePlayer(id),

    saveSeason: async (s: Omit<Season, "id">, id?: string): Promise<Saved<Season>> =>
      http
        ? saved(
            ["seasons"],
            (w) => (id ? w.updateSeason(id, s, versionOf(league.seasons, id)) : w.createSeason(s)),
            toSeason,
          )
        : league.saveSeason(s, id),
    deleteSeason: async (id: string): Promise<Done> =>
      http ? done(["seasons"], (w) => w.deleteSeason(id)) : league.deleteSeason(id),

    saveTournament: async (t: Omit<Tournament, "id">, id?: string): Promise<Saved<Tournament>> => {
      if (!http) return league.saveTournament(t, id);
      return saved(
        ["tournaments"],
        async (w) => {
          const before = league.tournaments.find((x) => x.id === id)?.teamIds ?? [];
          let item = id
            ? await w.updateTournament(id, t, versionOf(league.tournaments, id))
            : await w.createTournament(t);
          // Las inscripciones tienen su propio endpoint. El torneo ya quedó guardado: si una falla se
          // avisa sin repetir la creación.
          try {
            for (const x of before.filter((x) => !t.teamIds.includes(x)))
              item = await w.withdraw(item.id, x);
            for (const x of t.teamIds.filter((x) => !before.includes(x)))
              item = await w.enroll(item.id, x);
          } catch (e) {
            toast.error("No se guardaron todas las inscripciones", { description: writeError(e) });
          }
          return item;
        },
        toTournament,
      );
    },
    deleteTournament: async (id: string): Promise<Done> =>
      http
        ? done(["tournaments", "matches"], (w) => w.deleteTournament(id))
        : league.deleteTournament(id),
    setInscription: async (id: string, teamId: string, on: boolean): Promise<Done> =>
      http
        ? done(["tournaments"], (w) => (on ? w.enroll(id, teamId) : w.withdraw(id, teamId)))
        : league.setInscription(id, teamId, on),
    setTournamentStatus: async (id: string, to: TournamentStatus): Promise<Done> =>
      http
        ? done(["tournaments"], (w) =>
            w.tournamentStatus(id, to, versionOf(league.tournaments, id)),
          )
        : league.setTournamentStatus(id, to),
    setGroups: async (id: string, groups: string[][]): Promise<Done> =>
      http
        ? done(["tournaments"], (w) => w.groups(id, groups, versionOf(league.tournaments, id)))
        : league.setGroups(id, groups),
    generateTournamentSchedule: async (id: string): Promise<Generated> => {
      if (!http) return league.generateTournamentSchedule(id);
      const r = await run(["tournaments", "matches"], (w) => w.schedule(id));
      return r.ok
        ? { ok: true, count: r.value.created.length }
        : { ok: false, error: reason(r.error) };
    },
    generateTournamentNextRound: async (id: string): Promise<Generated> => {
      if (!http) return league.generateTournamentNextRound(id);
      const r = await run(["tournaments", "matches"], (w) => w.nextRound(id));
      return r.ok
        ? { ok: true, count: r.value.created.length }
        : { ok: false, error: reason(r.error) };
    },

    saveMatch: async (m: MatchInput, id?: string): Promise<Saved<Match>> =>
      http
        ? saved(
            ["matches"],
            (w) => (id ? w.updateMatch(id, m, versionOf(league.matches, id)) : w.createMatch(m)),
            toMatch,
          )
        : league.saveMatch(m, id),
    deleteMatch: async (id: string): Promise<Done> =>
      http ? done(["matches"], (w) => w.deleteMatch(id)) : league.deleteMatch(id),
    setMatchStatus: async (id: string, to: MatchStatus): Promise<Done> =>
      http
        ? done(["matches"], (w) => w.matchStatus(id, to, versionOf(league.matches, id)))
        : league.setMatchStatus(id, to),
    setSquad: async (id: string, side: "home" | "away", ids: string[]): Promise<Done> =>
      http
        ? done(["matches"], (w) => w.squad(id, side, [...new Set(ids)]))
        : league.setSquad(id, side, ids),
    addEvent: async (id: string, e: EventInput): Promise<EventSaved> => {
      if (!http) return league.addEvent(id, e);
      const r = await saved(
        ["matches"],
        (w) => w.addEvent(id, e),
        (x): EventInput => x,
      );
      return r.ok ? { ok: true } : r;
    },
    removeEvent: async (matchId: string, eventId: string): Promise<Done> =>
      http
        ? done(["matches"], (w) => w.removeEvent(matchId, eventId))
        : league.removeEvent(eventId),
    setMatchNotes: async (id: string, notes: string): Promise<Done> =>
      http ? done(["matches"], (w) => w.notes(id, notes)) : league.setMatchNotes(id, notes),
    setPenalties: async (id: string, home: number, away: number): Promise<Done> =>
      http
        ? done(["matches"], (w) => w.penalties(id, home, away))
        : league.setPenalties(id, home, away),
  };
}
