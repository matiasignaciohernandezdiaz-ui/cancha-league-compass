import { createContext, useContext, useMemo, useState, type ReactNode } from "react";
import { shortCode, validateTeam } from "@/features/teams/validation";
import {
  initialEvents,
  initialMatches,
  initialPlayers,
  initialSeasons,
  initialTeams,
  initialTournaments,
} from "./mock-data";
import { playerHasHistory, removeTeam } from "./selectors";
import {
  formatLocked,
  inscriptionError,
  inscriptionsOpen,
  transitionError,
} from "./tournament-rules";
import {
  eventErrors,
  eventsOpen,
  matchTransitionError,
  squadError,
  withSyncedScore,
  type EventInput,
} from "./match-rules";
import { generateNextRound, generateSchedule, groupsError, type GenResult } from "./fixtures";
import { validateFine, validateSanction } from "./discipline-rules";
import type {
  Fine,
  FineStatus,
  Sanction,
  Match,
  MatchEvent,
  MatchStatus,
  Player,
  Result,
  Season,
  TeamInput,
  TeamRecord,
  Tournament,
  TournamentStatus,
} from "./types";
import { validateMatch, validatePlayer, validateSeason, validateTournament } from "./validation";

/** Resultado de una acción sin entidad devuelta (para mostrar el motivo en un toast). */
export type ActionResult = { ok: true } | { ok: false; error: string };
/** Datos de programación de un partido (lo demás lo gestiona el centro del partido). */
export type MatchInput = Pick<
  Match,
  "tournamentId" | "stage" | "round" | "group" | "homeId" | "awayId" | "date" | "time" | "venue"
>;

// Estado compartido único de la liga, en memoria (se pierde al recargar).
// Cada acción es el punto donde irá la llamada REST a la API ASP.NET Core.
const uid = () => crypto.randomUUID();
const hasErrors = (e: object) => Object.keys(e).length > 0;
const today = () => new Date().toISOString().slice(0, 10);
const fail = (error: string): ActionResult => ({ ok: false, error });
const openMatch = (m: Match) => m.status !== "finalizado" && m.status !== "cancelado";

function useLeagueState() {
  const [teams, setTeams] = useState<TeamRecord[]>(initialTeams);
  const [players, setPlayers] = useState<Player[]>(initialPlayers);
  const [seasons, setSeasons] = useState<Season[]>(initialSeasons);
  const [tournaments, setTournaments] = useState<Tournament[]>(initialTournaments);
  const [matches, setMatches] = useState<Match[]>(initialMatches);
  const [events, setEvents] = useState<MatchEvent[]>(initialEvents);
  const [sanctions, setSanctions] = useState<Sanction[]>([]);
  const [fines, setFines] = useState<Fine[]>([]);

  const getTeam = (id: string) => teams.find((t) => t.id === id);
  const getMatch = (id: string) => matches.find((m) => m.id === id);
  const replaceMatch = (m: Match) => setMatches((p) => p.map((x) => (x.id === m.id ? m : x)));

  // ---------- Equipos ----------
  const createTeam = (input: TeamInput): Result<TeamRecord> => {
    const errors = validateTeam(input, teams);
    if (hasErrors(errors)) return { ok: false, errors };
    const item: TeamRecord = {
      ...input,
      name: input.name.trim(),
      coach: input.coach.trim(),
      id: uid(),
      short: shortCode(input.name),
      createdAt: today(),
    };
    setTeams((p) => [item, ...p]);
    return { ok: true, item };
  };
  const updateTeam = (id: string, input: TeamInput): Result<TeamRecord> => {
    const current = teams.find((t) => t.id === id);
    if (!current) return { ok: false, errors: { name: "El equipo ya no existe." } };
    const errors = validateTeam(input, teams, id);
    if (hasErrors(errors)) return { ok: false, errors };
    const item: TeamRecord = {
      ...current,
      ...input,
      name: input.name.trim(),
      coach: input.coach.trim(),
      short: current.name === input.name.trim() ? current.short : shortCode(input.name),
    };
    setTeams((p) => p.map((t) => (t.id === id ? item : t)));
    return { ok: true, item };
  };
  /** Borra el equipo junto a sus jugadores, partidos y eventos, y lo retira de los torneos. */
  const deleteTeam = (id: string) => {
    const next = removeTeam({ teams, players, tournaments, matches, events }, id);
    setTeams(next.teams);
    setPlayers(next.players);
    setTournaments(next.tournaments);
    setMatches(next.matches);
    setEvents(next.events);
    const gonePlayers = new Set(players.filter((p) => p.teamId === id).map((p) => p.id));
    setSanctions((p) => p.filter((s) => !gonePlayers.has(s.playerId)));
    setFines((p) =>
      p.filter((f) => f.teamId !== id && !(f.playerId && gonePlayers.has(f.playerId))),
    );
  };

  // ---------- Jugadores ----------
  const savePlayer = (input: Omit<Player, "id">, id?: string): Result<Player> => {
    const errors = validatePlayer(input, players, id);
    const current = id ? players.find((p) => p.id === id) : undefined;
    if (current && current.teamId !== input.teamId) {
      const pending = matches.some(
        (m) => openMatch(m) && (m.homeSquad.includes(id!) || m.awaySquad.includes(id!)),
      );
      if (pending)
        errors.teamId =
          "Está convocado en un partido pendiente: quítalo de esa convocatoria antes de cambiarlo de equipo.";
    }
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Player = {
      ...input,
      firstName: input.firstName.trim(),
      lastName: input.lastName.trim(),
      id: id ?? uid(),
    };
    setPlayers((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  /** Bloqueado si el jugador tiene historial (eventos o partidos jugados) o está convocado. */
  const deletePlayer = (id: string): ActionResult => {
    if (playerHasHistory(matches, events, id))
      return fail(
        "Tiene partidos o eventos registrados. Para conservar el historial, cámbiale el estado en lugar de eliminarlo.",
      );
    if (matches.some((m) => m.homeSquad.includes(id) || m.awaySquad.includes(id)))
      return fail("Está convocado en un partido: quítalo de la convocatoria primero.");
    if (sanctions.some((s) => s.playerId === id) || fines.some((f) => f.playerId === id))
      return fail("Tiene sanciones o multas registradas: consérvalo para mantener su historial.");
    setPlayers((p) => p.filter((x) => x.id !== id));
    return { ok: true };
  };

  // ---------- Temporadas ----------
  const saveSeason = (input: Omit<Season, "id">, id?: string): Result<Season> => {
    const errors = validateSeason(input, seasons, id);
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Season = { ...input, name: input.name.trim(), id: id ?? uid() };
    setSeasons((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  const deleteSeason = (id: string): ActionResult => {
    const used = tournaments.filter((t) => t.seasonId === id).length;
    if (used)
      return fail(`Tiene ${used === 1 ? "1 torneo asociado" : `${used} torneos asociados`}.`);
    setSeasons((p) => p.filter((x) => x.id !== id));
    return { ok: true };
  };

  // ---------- Torneos ----------
  const saveTournament = (input: Omit<Tournament, "id">, id?: string): Result<Tournament> => {
    const current = id ? tournaments.find((t) => t.id === id) : undefined;
    if (id && !current) return { ok: false, errors: { name: "El torneo ya no existe." } };
    const errors = validateTournament(input, tournaments, id);
    if (!seasons.some((s) => s.id === input.seasonId))
      errors.seasonId = "Selecciona una temporada.";
    if (current && formatLocked(current, matches)) {
      const changed =
        input.format !== current.format ||
        input.groupCount !== current.groupCount ||
        input.qualifiersPerGroup !== current.qualifiersPerGroup;
      if (changed)
        errors.format =
          "El formato no se puede cambiar: el torneo ya está activo o tiene partidos.";
    }
    if (current && !inscriptionsOpen(current) && input.teamIds.join() !== current.teamIds.join())
      errors.teamIds = "Las inscripciones están cerradas para este torneo.";
    if (hasErrors(errors)) return { ok: false, errors };
    const grupos = input.format === "grupos";
    const item: Tournament = {
      ...input,
      name: input.name.trim(),
      description: input.description.trim(),
      groupCount: grupos ? input.groupCount : undefined,
      qualifiersPerGroup: grupos ? input.qualifiersPerGroup : undefined,
      groups: grupos ? current?.groups : undefined,
      id: id ?? uid(),
    };
    setTournaments((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  const deleteTournament = (id: string) => {
    const gone = new Set(matches.filter((m) => m.tournamentId === id).map((m) => m.id));
    setTournaments((p) => p.filter((x) => x.id !== id));
    setMatches((p) => p.filter((m) => m.tournamentId !== id));
    setEvents((p) => p.filter((e) => !gone.has(e.matchId)));
    setSanctions((p) => p.filter((s) => s.tournamentId !== id));
  };

  // ---------- Disciplina (sanciones manuales y multas) ----------
  const saveSanction = (input: Omit<Sanction, "id">, id?: string): Result<Sanction> => {
    const errors = validateSanction(input, { players, tournaments });
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Sanction = { ...input, reason: input.reason.trim(), id: id ?? uid() };
    setSanctions((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  const deleteSanction = (id: string) => setSanctions((p) => p.filter((x) => x.id !== id));
  const saveFine = (input: Omit<Fine, "id">, id?: string): Result<Fine> => {
    const errors = validateFine(input, { players, teams });
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Fine = {
      ...input,
      playerId: input.playerId || undefined,
      teamId: input.teamId || undefined,
      reason: input.reason.trim(),
      id: id ?? uid(),
    };
    setFines((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  const deleteFine = (id: string) => setFines((p) => p.filter((x) => x.id !== id));
  const setFineStatus = (id: string, status: FineStatus) =>
    setFines((p) => p.map((x) => (x.id === id ? { ...x, status } : x)));

  /** Inscribe (enroll=true) o retira un equipo respetando las reglas del torneo. */
  const setInscription = (tournamentId: string, teamId: string, enroll: boolean): ActionResult => {
    const t = tournaments.find((x) => x.id === tournamentId);
    if (!t) return fail("El torneo ya no existe.");
    if (enroll && !teams.some((x) => x.id === teamId)) return fail("El equipo ya no existe.");
    const error = inscriptionError(t, teamId, enroll, matches);
    if (error) return fail(error);
    setTournaments((p) =>
      p.map((x) =>
        x.id !== tournamentId
          ? x
          : {
              ...x,
              teamIds: enroll ? [...x.teamIds, teamId] : x.teamIds.filter((id) => id !== teamId),
            },
      ),
    );
    return { ok: true };
  };

  /** Activa, finaliza, archiva… validando la transición. */
  const setTournamentStatus = (tournamentId: string, to: TournamentStatus): ActionResult => {
    const t = tournaments.find((x) => x.id === tournamentId);
    if (!t) return fail("El torneo ya no existe.");
    const error = transitionError(t, to, matches);
    if (error) return fail(error);
    setTournaments((p) => p.map((x) => (x.id === tournamentId ? { ...x, status: to } : x)));
    return { ok: true };
  };

  /** Asigna los equipos a los grupos (solo formato grupos y antes de generar la fase de grupos). */
  const setGroups = (tournamentId: string, groups: string[][]): ActionResult => {
    const t = tournaments.find((x) => x.id === tournamentId);
    if (!t || t.format !== "grupos") return fail("El torneo no es de grupos.");
    if (t.status === "finalizado" || t.status === "archivado") return fail("El torneo ya terminó.");
    if (matches.some((m) => m.tournamentId === t.id && m.stage === "grupo"))
      return fail("La fase de grupos ya fue generada.");
    const error = groupsError(t, groups);
    if (error) return fail(error);
    setTournaments((p) => p.map((x) => (x.id === tournamentId ? { ...x, groups } : x)));
    return { ok: true };
  };

  const addGenerated = (
    res: GenResult,
  ): { ok: true; count: number } | { ok: false; error: string } => {
    if (!res.ok) return { ok: false, error: res.error };
    const created = res.matches.map((m) => ({ ...m, id: uid() }));
    setMatches((p) => [...p, ...created]);
    return { ok: true, count: created.length };
  };
  /** Genera el primer calendario según el formato (liga, fase de grupos o llaves). */
  const generateTournamentSchedule = (tournamentId: string) => {
    const t = tournaments.find((x) => x.id === tournamentId);
    return t
      ? addGenerated(generateSchedule(t, matches))
      : { ok: false as const, error: "El torneo ya no existe." };
  };
  /** Genera la siguiente ronda eliminatoria con los ganadores (o los cruces tras los grupos). */
  const generateTournamentNextRound = (tournamentId: string) => {
    const t = tournaments.find((x) => x.id === tournamentId);
    return t
      ? addGenerated(generateNextRound(t, matches))
      : { ok: false as const, error: "El torneo ya no existe." };
  };

  // ---------- Partidos ----------
  const saveMatch = (input: MatchInput, id?: string): Result<Match> => {
    const current = id ? getMatch(id) : undefined;
    if (id && !current) return { ok: false, errors: { homeId: "El partido ya no existe." } };
    if (current && current.status !== "programado" && current.status !== "suspendido")
      return {
        ok: false,
        errors: { status: "Solo se reprograman partidos programados o suspendidos." },
      };
    const draft: Omit<Match, "id"> = {
      notes: "",
      homeSquad: [],
      awaySquad: [],
      ...current,
      ...input,
      group: input.stage === "grupo" ? input.group : undefined,
      venue: input.venue.trim(),
      status: current?.status ?? "programado",
    };
    if (current && (current.homeId !== input.homeId || current.awayId !== input.awayId)) {
      // Cambiar los equipos invalida la convocatoria anterior.
      if (events.some((e) => e.matchId === id))
        return { ok: false, errors: { homeId: "El partido ya tiene eventos." } };
      if (current.homeId !== input.homeId) draft.homeSquad = [];
      if (current.awayId !== input.awayId) draft.awaySquad = [];
    }
    const errors = validateMatch(
      draft,
      tournaments.find((t) => t.id === input.tournamentId),
      matches,
      id,
    );
    if (hasErrors(errors)) return { ok: false, errors };
    const item = withSyncedScore({ ...draft, id: id ?? uid() }, events);
    setMatches((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [...p, item]));
    return { ok: true, item };
  };

  const deleteMatch = (id: string): ActionResult => {
    const m = getMatch(id);
    if (!m) return fail("El partido ya no existe.");
    if (
      m.stage === "eliminatoria" &&
      matches.some(
        (x) => x.tournamentId === m.tournamentId && x.stage === "eliminatoria" && x.round > m.round,
      )
    )
      return fail("Ya existe la ronda siguiente que depende de este partido.");
    setMatches((p) => p.filter((x) => x.id !== id));
    setEvents((p) => p.filter((e) => e.matchId !== id));
    return { ok: true };
  };

  const setMatchStatus = (id: string, to: MatchStatus): ActionResult => {
    const m = getMatch(id);
    if (!m) return fail("El partido ya no existe.");
    const error = matchTransitionError(m, to, {
      tournament: tournaments.find((t) => t.id === m.tournamentId),
      matches,
      today: today(),
    });
    if (error) return fail(error);
    replaceMatch(withSyncedScore({ ...m, status: to }, events));
    return { ok: true };
  };

  const setSquad = (matchId: string, side: "home" | "away", playerIds: string[]): ActionResult => {
    const m = getMatch(matchId);
    if (!m) return fail("El partido ya no existe.");
    const error = squadError(m, side, playerIds, players, events);
    if (error) return fail(error);
    replaceMatch({ ...m, [side === "home" ? "homeSquad" : "awaySquad"]: [...new Set(playerIds)] });
    return { ok: true };
  };

  type EventResult =
    { ok: true } | { ok: false; errors: Partial<Record<keyof EventInput, string>> };
  const addEvent = (matchId: string, input: EventInput): EventResult => {
    const m = getMatch(matchId);
    if (!m) return { ok: false, errors: { type: "El partido ya no existe." } };
    const clean: EventInput = {
      ...input,
      assistPlayerId: input.type === "gol" ? input.assistPlayerId || undefined : undefined,
      playerInId: input.type === "sustitucion" ? input.playerInId || undefined : undefined,
    };
    const errors = eventErrors(m, clean, events);
    if (hasErrors(errors)) return { ok: false, errors };
    const next = [...events, { ...clean, id: uid(), matchId }];
    setEvents(next);
    replaceMatch(withSyncedScore(m, next));
    return { ok: true };
  };

  const removeEvent = (eventId: string): ActionResult => {
    const e = events.find((x) => x.id === eventId);
    const m = e ? getMatch(e.matchId) : undefined;
    if (!e || !m) return fail("El evento ya no existe.");
    if (!eventsOpen(m))
      return fail("Solo se editan eventos con el partido en juego o en descanso.");
    const next = events.filter((x) => x.id !== eventId);
    setEvents(next);
    replaceMatch(withSyncedScore(m, next));
    return { ok: true };
  };

  const setMatchNotes = (id: string, notes: string): ActionResult => {
    const m = getMatch(id);
    if (!m) return fail("El partido ya no existe.");
    if (notes.length > 500) return fail("Máximo 500 caracteres.");
    replaceMatch({ ...m, notes: notes.trim() });
    return { ok: true };
  };

  /** Penales: solo eliminatorias empatadas, con el partido en juego o en descanso. */
  const setPenalties = (id: string, home: number, away: number): ActionResult => {
    const m = getMatch(id);
    if (!m) return fail("El partido ya no existe.");
    if (m.stage !== "eliminatoria") return fail("Solo las eliminatorias se definen por penales.");
    if (!eventsOpen(m)) return fail("El partido debe estar en juego o en descanso.");
    if (m.homeGoals !== m.awayGoals) return fail("Los penales solo aplican si hay empate.");
    if (![home, away].every((v) => Number.isInteger(v) && v >= 0 && v <= 30))
      return fail("Indica penales válidos.");
    if (home === away) return fail("Los penales no pueden terminar empatados.");
    replaceMatch({ ...m, homePenalties: home, awayPenalties: away });
    return { ok: true };
  };

  return {
    teams,
    players,
    seasons,
    tournaments,
    matches,
    events,
    sanctions,
    fines,
    saveSanction,
    deleteSanction,
    saveFine,
    deleteFine,
    setFineStatus,
    getTeam,
    getMatch,
    createTeam,
    updateTeam,
    deleteTeam,
    savePlayer,
    deletePlayer,
    saveSeason,
    deleteSeason,
    saveTournament,
    deleteTournament,
    setInscription,
    setTournamentStatus,
    setGroups,
    generateTournamentSchedule,
    generateTournamentNextRound,
    saveMatch,
    deleteMatch,
    setMatchStatus,
    setSquad,
    addEvent,
    removeEvent,
    setMatchNotes,
    setPenalties,
  };
}

type League = ReturnType<typeof useLeagueState>;
const LeagueContext = createContext<League | null>(null);

export function LeagueProvider({ children }: { children: ReactNode }) {
  const state = useLeagueState();
  return <LeagueContext.Provider value={state}>{children}</LeagueContext.Provider>;
}

export function useLeague() {
  const ctx = useContext(LeagueContext);
  if (!ctx) throw new Error("useLeague debe usarse dentro de LeagueProvider");
  return ctx;
}

/** Utilidades de lectura relacional. */
export function useLookups() {
  const { seasons, tournaments } = useLeague();
  return useMemo(
    () => ({
      season: (id: string) => seasons.find((s) => s.id === id),
      tournament: (id: string) => tournaments.find((t) => t.id === id),
    }),
    [seasons, tournaments],
  );
}
