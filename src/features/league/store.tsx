import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { ApiLeagueSync, type RemoteReads } from "./ApiLeagueSync";
import { shortCode, validateTeam } from "@/features/teams/validation";
import { emptyData, seedData, type LeagueData, type LeagueRepository } from "./persistence";
import { leagueRepository } from "@/api";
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
import {
  actorOf,
  can,
  DENIED,
  type Action,
  type Actor,
  type PermissionContext,
} from "./permissions";
import { useAuth } from "@/features/auth/auth-state";
import type { UserDto } from "@/api/contracts";
import { activationError, validateUser, type UserErrors, type UserInput } from "./user-rules";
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
  User,
  UserPreferences,
  UserRole,
} from "./types";
import { validateMatch, validatePlayer, validateSeason, validateTournament } from "./validation";

/** Resultado de una acción sin entidad devuelta (para mostrar el motivo en un toast). */
export type ActionResult = { ok: true } | { ok: false; error: string };
/** Datos de programación de un partido (lo demás lo gestiona el centro del partido). */
export type MatchInput = Pick<
  Match,
  | "tournamentId"
  | "stage"
  | "round"
  | "group"
  | "homeId"
  | "awayId"
  | "date"
  | "time"
  | "venue"
  | "refereeId"
>;
export type UserResult = { ok: true; item: User } | { ok: false; errors: UserErrors };
export type ProfileInput = Pick<User, "name" | "photoUrl" | "preferences">;

// Estado compartido único de la liga. Los datos llegan de un LeagueRepository (src/api): hoy la demo en localStorage.
// Cada acción es el punto donde irá la llamada REST a la API ASP.NET Core.
// Los permisos se comprueban aquí además de en la interfaz, pero NO son seguridad real:
// el backend deberá validar la sesión (JWT) y aplicar la misma matriz (permissions.ts).
const uid = () => crypto.randomUUID();
const hasErrors = (e: object) => Object.keys(e).length > 0;
const today = () => new Date().toISOString().slice(0, 10);
const fail = (error: string): ActionResult => ({ ok: false, error });
const openMatch = (m: Match) => m.status !== "finalizado" && m.status !== "cancelado";

/** Usuario de la interfaz a partir del de la sesión real (sin roles ni versión). */
const toUser = ({ roles: _roles, version: _version, ...user }: UserDto): User => user;
/** Actor con los roles que informa el backend; sin sesión o inactivo actúa como Público. */
function apiActor(user: UserDto | undefined): Actor {
  if (!user?.active) return { roles: ["publico"] };
  return { user: toUser(user), roles: user.roles.length ? user.roles : ["publico"] };
}

function useLeagueState(repo: LeagueRepository) {
  const auth = useAuth();
  // En modo api nunca se muestran datos de demostración, ni siquiera antes de cargar.
  const seed = auth.mode === "api" ? emptyData() : seedData();
  const [teams, setTeams] = useState<TeamRecord[]>(seed.teams);
  const [players, setPlayers] = useState<Player[]>(seed.players);
  const [seasons, setSeasons] = useState<Season[]>(seed.seasons);
  const [tournaments, setTournaments] = useState<Tournament[]>(seed.tournaments);
  const [matches, setMatches] = useState<Match[]>(seed.matches);
  const [events, setEvents] = useState<MatchEvent[]>(seed.events);
  const [sanctions, setSanctions] = useState<Sanction[]>(seed.sanctions);
  const [fines, setFines] = useState<Fine[]>(seed.fines);
  const [users, setUsers] = useState<User[]>(seed.users);
  const [userRoles, setUserRoles] = useState<UserRole[]>(seed.userRoles);
  // Sesión de demostración: solo el id del usuario elegido (sin contraseñas ni tokens).
  const [currentUserId, setCurrentUserId] = useState<string | undefined>(seed.currentUserId);
  const [notificationsRead, setNotificationsRead] = useState<Record<string, string[]>>({});
  // La carga ocurre tras montar (el render del servidor usa siempre la semilla).
  const [hydrated, setHydrated] = useState(false);

  const applyData = (d: LeagueData) => {
    setTeams(d.teams);
    setPlayers(d.players);
    setSeasons(d.seasons);
    setTournaments(d.tournaments);
    setMatches(d.matches);
    setEvents(d.events);
    setSanctions(d.sanctions);
    setFines(d.fines);
    setUsers(d.users);
    setUserRoles(d.userRoles);
    setCurrentUserId(d.currentUserId);
    setNotificationsRead(d.notificationsRead);
  };
  /** Modo api: listas leídas del backend (reemplazan por completo las de esos módulos). */
  const applyRemote = useCallback((d: RemoteReads) => {
    setTeams(d.teams);
    setPlayers(d.players);
    setSeasons(d.seasons);
    setTournaments(d.tournaments);
    setMatches(d.matches);
  }, []);
  useEffect(() => {
    const stored = repo.load();
    if (stored) applyData(stored);
    setHydrated(true);
  }, [repo]);
  useEffect(() => {
    if (!hydrated) return;
    repo.save({
      teams,
      players,
      seasons,
      tournaments,
      matches,
      events,
      sanctions,
      fines,
      users,
      userRoles,
      currentUserId,
      notificationsRead,
    });
  }, [
    repo,
    hydrated,
    teams,
    players,
    seasons,
    tournaments,
    matches,
    events,
    sanctions,
    fines,
    users,
    userRoles,
    currentUserId,
    notificationsRead,
  ]);
  /** Vuelve a los datos de demostración originales (borra lo guardado en este navegador). Solo admin. */
  const resetDemo = (): ActionResult => {
    if (auth.mode === "api" || !allowed("demo.reset")) return fail(DENIED);
    repo.clear();
    applyData(seedData());
    return { ok: true };
  };

  // Modo api: el usuario y sus roles los da la sesión real del backend; modo demo: el elegido en el store.
  const sessionUser = auth.mode === "api" ? auth.user : undefined;
  const currentUser =
    auth.mode === "api"
      ? sessionUser && toUser(sessionUser)
      : users.find((u) => u.id === currentUserId && u.active);
  const actor = auth.mode === "api" ? apiActor(sessionUser) : actorOf(currentUser, userRoles);
  // En modo api el store no acepta cambios: escribe el servidor (actions.ts).
  const allowed = (a: Action, ctx: PermissionContext = {}) =>
    auth.mode !== "api" && can(actor, a, ctx);

  const getTeam = (id: string) => teams.find((t) => t.id === id);
  const getMatch = (id: string) => matches.find((m) => m.id === id);
  const replaceMatch = (m: Match) => setMatches((p) => p.map((x) => (x.id === m.id ? m : x)));

  // ---------- Sesión de demostración (en modo api, la sesión está en useAuth) ----------
  const login = (userId: string): ActionResult => {
    if (auth.mode === "api") return fail("Ingresa con tu correo y contraseña.");
    const u = users.find((x) => x.id === userId);
    if (!u) return fail("El usuario no existe.");
    if (!u.active) return fail("El usuario está desactivado.");
    setCurrentUserId(userId);
    return { ok: true };
  };
  const logout = () => (auth.mode === "api" ? auth.logout() : setCurrentUserId(undefined));
  /** Marca notificaciones como leídas para el usuario actual (o el visitante). */
  const markNotificationsRead = (ids: string[]) => {
    const key = currentUser?.id ?? "publico";
    setNotificationsRead((p) => {
      const set = new Set([...(p[key] ?? []), ...ids]);
      return set.size === (p[key]?.length ?? 0) ? p : { ...p, [key]: [...set] };
    });
  };

  // ---------- Equipos ----------
  const createTeam = (input: TeamInput): Result<TeamRecord> => {
    if (!allowed("team.create")) return { ok: false, errors: { name: DENIED } };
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
    if (!allowed("team.edit", { teamId: id })) return { ok: false, errors: { name: DENIED } };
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
  /** Borra el equipo con sus jugadores, partidos y eventos; lo retira de torneos; su delegado queda sin equipo. */
  const deleteTeam = (id: string): ActionResult => {
    if (!allowed("team.delete", { teamId: id })) return fail(DENIED);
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
    setUsers((p) => p.map((u) => (u.teamId === id ? { ...u, teamId: undefined } : u)));
    return { ok: true };
  };

  // ---------- Jugadores ----------
  const savePlayer = (input: Omit<Player, "id">, id?: string): Result<Player> => {
    const current = id ? players.find((p) => p.id === id) : undefined;
    const ok = current
      ? allowed("player.edit", { teamId: current.teamId, targetTeamId: input.teamId })
      : allowed("player.create", { teamId: input.teamId });
    if (!ok) return { ok: false, errors: { teamId: DENIED } };
    const errors = validatePlayer(input, players, id);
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
    const p = players.find((x) => x.id === id);
    if (!p) return fail("El jugador ya no existe.");
    if (!allowed("player.delete", { teamId: p.teamId })) return fail(DENIED);
    if (playerHasHistory(matches, events, id))
      return fail(
        "Tiene partidos o eventos registrados. Para conservar el historial, cámbiale el estado en lugar de eliminarlo.",
      );
    if (matches.some((m) => m.homeSquad.includes(id) || m.awaySquad.includes(id)))
      return fail("Está convocado en un partido: quítalo de la convocatoria primero.");
    if (sanctions.some((s) => s.playerId === id) || fines.some((f) => f.playerId === id))
      return fail("Tiene sanciones o multas registradas: consérvalo para mantener su historial.");
    setPlayers((prev) => prev.filter((x) => x.id !== id));
    return { ok: true };
  };

  // ---------- Temporadas ----------
  const saveSeason = (input: Omit<Season, "id">, id?: string): Result<Season> => {
    if (!allowed("competition.manage")) return { ok: false, errors: { name: DENIED } };
    const errors = validateSeason(input, seasons, id);
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Season = { ...input, name: input.name.trim(), id: id ?? uid() };
    setSeasons((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  const deleteSeason = (id: string): ActionResult => {
    if (!allowed("competition.manage")) return fail(DENIED);
    const used = tournaments.filter((t) => t.seasonId === id).length;
    if (used)
      return fail(`Tiene ${used === 1 ? "1 torneo asociado" : `${used} torneos asociados`}.`);
    setSeasons((p) => p.filter((x) => x.id !== id));
    return { ok: true };
  };

  // ---------- Torneos ----------
  const saveTournament = (input: Omit<Tournament, "id">, id?: string): Result<Tournament> => {
    if (!allowed("competition.manage")) return { ok: false, errors: { name: DENIED } };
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
  const deleteTournament = (id: string): ActionResult => {
    if (!allowed("competition.manage")) return fail(DENIED);
    const gone = new Set(matches.filter((m) => m.tournamentId === id).map((m) => m.id));
    setTournaments((p) => p.filter((x) => x.id !== id));
    setMatches((p) => p.filter((m) => m.tournamentId !== id));
    setEvents((p) => p.filter((e) => !gone.has(e.matchId)));
    setSanctions((p) => p.filter((s) => s.tournamentId !== id));
    return { ok: true };
  };

  // ---------- Disciplina (sanciones manuales y multas) ----------
  const saveSanction = (input: Omit<Sanction, "id">, id?: string): Result<Sanction> => {
    if (!allowed("discipline.manage")) return { ok: false, errors: { reason: DENIED } };
    // El equipo se fija al registrar; al editar se conserva si el jugador es el mismo.
    const prev = id ? sanctions.find((x) => x.id === id) : undefined;
    const teamId =
      prev && prev.playerId === input.playerId && prev.teamId
        ? prev.teamId
        : players.find((p) => p.id === input.playerId)?.teamId;
    const data = { ...input, teamId };
    const errors = validateSanction(data, { players, tournaments });
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Sanction = { ...data, reason: input.reason.trim(), id: id ?? uid() };
    setSanctions((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  const deleteSanction = (id: string): ActionResult => {
    if (!allowed("discipline.manage")) return fail(DENIED);
    setSanctions((p) => p.filter((x) => x.id !== id));
    return { ok: true };
  };
  const saveFine = (input: Omit<Fine, "id">, id?: string): Result<Fine> => {
    if (!allowed("discipline.manage")) return { ok: false, errors: { reason: DENIED } };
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
  const deleteFine = (id: string): ActionResult => {
    if (!allowed("discipline.manage")) return fail(DENIED);
    setFines((p) => p.filter((x) => x.id !== id));
    return { ok: true };
  };
  const setFineStatus = (id: string, status: FineStatus): ActionResult => {
    if (!allowed("discipline.manage")) return fail(DENIED);
    setFines((p) => p.map((x) => (x.id === id ? { ...x, status } : x)));
    return { ok: true };
  };

  /** Inscribe (enroll=true) o retira un equipo respetando las reglas del torneo. */
  const setInscription = (tournamentId: string, teamId: string, enroll: boolean): ActionResult => {
    if (!allowed("competition.manage")) return fail(DENIED);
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
    if (!allowed("competition.manage")) return fail(DENIED);
    const t = tournaments.find((x) => x.id === tournamentId);
    if (!t) return fail("El torneo ya no existe.");
    const error = transitionError(t, to, matches);
    if (error) return fail(error);
    setTournaments((p) => p.map((x) => (x.id === tournamentId ? { ...x, status: to } : x)));
    return { ok: true };
  };

  /** Asigna los equipos a los grupos (solo formato grupos y antes de generar la fase de grupos). */
  const setGroups = (tournamentId: string, groups: string[][]): ActionResult => {
    if (!allowed("competition.manage")) return fail(DENIED);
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

  type GenActionResult = { ok: true; count: number } | { ok: false; error: string };
  const addGenerated = (res: GenResult): GenActionResult => {
    if (!res.ok) return { ok: false, error: res.error };
    const created = res.matches.map((m) => ({ ...m, id: uid() }));
    setMatches((p) => [...p, ...created]);
    return { ok: true, count: created.length };
  };
  /** Genera el primer calendario según el formato (liga, fase de grupos o llaves). */
  const generateTournamentSchedule = (tournamentId: string): GenActionResult => {
    if (!allowed("competition.manage")) return { ok: false, error: DENIED };
    const t = tournaments.find((x) => x.id === tournamentId);
    return t
      ? addGenerated(generateSchedule(t, matches))
      : { ok: false, error: "El torneo ya no existe." };
  };
  /** Genera la siguiente ronda eliminatoria con los ganadores (o los cruces tras los grupos). */
  const generateTournamentNextRound = (tournamentId: string): GenActionResult => {
    if (!allowed("competition.manage")) return { ok: false, error: DENIED };
    const t = tournaments.find((x) => x.id === tournamentId);
    return t
      ? addGenerated(generateNextRound(t, matches))
      : { ok: false, error: "El torneo ya no existe." };
  };

  // ---------- Partidos ----------
  /** Árbitros elegibles: usuarios activos con rol de árbitro/planillero. */
  const referees = users.filter(
    (u) => u.active && userRoles.some((r) => r.userId === u.id && r.role === "arbitro"),
  );

  const saveMatch = (input: MatchInput, id?: string): Result<Match> => {
    if (!allowed("match.schedule")) return { ok: false, errors: { status: DENIED } };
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
      refereeId: input.refereeId || undefined,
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
    if (draft.refereeId && !referees.some((u) => u.id === draft.refereeId))
      errors.refereeId = "Elige un árbitro activo.";
    if (hasErrors(errors)) return { ok: false, errors };
    const item = withSyncedScore({ ...draft, id: id ?? uid() }, events);
    setMatches((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [...p, item]));
    return { ok: true, item };
  };

  const deleteMatch = (id: string): ActionResult => {
    if (!allowed("match.schedule")) return fail(DENIED);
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
    if (!allowed("match.operate", { match: m })) return fail(DENIED);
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
    const teamId = side === "home" ? m.homeId : m.awayId;
    if (!allowed("match.squad", { match: m, teamId })) return fail(DENIED);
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
    if (!allowed("match.operate", { match: m })) return { ok: false, errors: { type: DENIED } };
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
    if (!allowed("match.operate", { match: m })) return fail(DENIED);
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
    if (!allowed("match.operate", { match: m })) return fail(DENIED);
    if (notes.length > 500) return fail("Máximo 500 caracteres.");
    replaceMatch({ ...m, notes: notes.trim() });
    return { ok: true };
  };

  /** Penales: solo eliminatorias empatadas, con el partido en juego o en descanso. */
  const setPenalties = (id: string, home: number, away: number): ActionResult => {
    const m = getMatch(id);
    if (!m) return fail("El partido ya no existe.");
    if (!allowed("match.operate", { match: m })) return fail(DENIED);
    if (m.stage !== "eliminatoria") return fail("Solo las eliminatorias se definen por penales.");
    if (!eventsOpen(m)) return fail("El partido debe estar en juego o en descanso.");
    if (m.homeGoals !== m.awayGoals) return fail("Los penales solo aplican si hay empate.");
    if (![home, away].every((v) => Number.isInteger(v) && v >= 0 && v <= 30))
      return fail("Indica penales válidos.");
    if (home === away) return fail("Los penales no pueden terminar empatados.");
    replaceMatch({ ...m, homePenalties: home, awayPenalties: away });
    return { ok: true };
  };

  // ---------- Usuarios (solo administradores) y perfil propio ----------
  const saveUser = (input: UserInput, id?: string): UserResult => {
    if (!allowed("users.manage")) return { ok: false, errors: { name: DENIED } };
    const current = id ? users.find((u) => u.id === id) : undefined;
    if (id && !current) return { ok: false, errors: { name: "El usuario ya no existe." } };
    const clean: UserInput = {
      ...input,
      name: input.name.trim(),
      email: input.email.trim().toLowerCase(),
      roles: [...new Set(input.roles)],
      teamId: input.roles.includes("delegado") ? input.teamId || undefined : undefined,
    };
    const errors = validateUser(clean, { users, userRoles, teams }, id);
    if (hasErrors(errors)) return { ok: false, errors };
    const { roles, ...data } = clean;
    const item: User = { ...data, id: id ?? uid(), preferences: current?.preferences ?? {} };
    setUsers((p) => (id ? p.map((u) => (u.id === id ? item : u)) : [...p, item]));
    setUserRoles((p) => [
      ...p.filter((r) => r.userId !== item.id),
      ...roles.map((role) => ({ userId: item.id, role })),
    ]);
    return { ok: true, item };
  };
  /** Desactivar en lugar de eliminar; siempre debe quedar un administrador activo. */
  const setUserActive = (id: string, active: boolean): ActionResult => {
    if (!allowed("users.manage")) return fail(DENIED);
    if (!users.some((u) => u.id === id)) return fail("El usuario ya no existe.");
    const error = activationError(id, active, users, userRoles);
    if (error) return fail(error);
    setUsers((p) => p.map((u) => (u.id === id ? { ...u, active } : u)));
    if (!active && id === currentUserId) setCurrentUserId(undefined);
    return { ok: true };
  };
  /** El usuario edita su nombre visible, foto y preferencias; no roles, estado, equipo ni correo. */
  const updateProfile = (input: ProfileInput): UserResult => {
    if (auth.mode === "api") return { ok: false, errors: { name: DENIED } };
    if (!currentUser) return { ok: false, errors: { name: "Ingresa para editar tu perfil." } };
    const name = input.name.trim();
    if (!name) return { ok: false, errors: { name: "El nombre es obligatorio." } };
    if (name.length > 60) return { ok: false, errors: { name: "Máximo 60 caracteres." } };
    const prefs: UserPreferences = {
      defaultTournamentId: tournaments.some((t) => t.id === input.preferences.defaultTournamentId)
        ? input.preferences.defaultTournamentId
        : undefined,
    };
    const item: User = { ...currentUser, name, photoUrl: input.photoUrl, preferences: prefs };
    setUsers((p) => p.map((u) => (u.id === item.id ? item : u)));
    return { ok: true, item };
  };

  return {
    applyRemote,
    teams,
    players,
    seasons,
    tournaments,
    matches,
    events,
    sanctions,
    fines,
    users,
    userRoles,
    referees,
    currentUser,
    actor,
    hydrated,
    resetDemo,
    notificationsRead,
    markNotificationsRead,
    login,
    logout,
    saveUser,
    setUserActive,
    updateProfile,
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

export function LeagueProvider({
  children,
  repository = leagueRepository,
}: {
  children: ReactNode;
  /** Origen de los datos: localStorage en la demo; la API REST en el futuro. */
  repository?: LeagueRepository;
}) {
  const state = useLeagueState(repository);
  const auth = useAuth();
  return (
    <LeagueContext.Provider value={state}>
      {auth.mode === "api" && auth.status === "ready" ? (
        <ApiLeagueSync
          http={auth.http}
          viewer={auth.user?.id ?? "publico"}
          apply={state.applyRemote}
        >
          {children}
        </ApiLeagueSync>
      ) : (
        children
      )}
    </LeagueContext.Provider>
  );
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
