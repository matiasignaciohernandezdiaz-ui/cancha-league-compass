// Reglas de negocio de los partidos (funciones puras). El backend deberá aplicar las mismas.
import type { Match, MatchEvent, MatchEventType, MatchStatus, Player, Tournament } from "./types";

export const MIN_SQUAD = 7; // mínimo reglamentario de jugadores por equipo
export const MAX_MINUTE = 130; // reglamentario + alargue + descuentos

/** Estados en los que el partido "está ocurriendo" o ya ocurrió (tiene marcador). */
const withScore: MatchStatus[] = ["en-vivo", "descanso", "finalizado", "suspendido"];
/** Estados que cuentan como pendientes para cerrar un torneo. */
export const pendingStatuses: MatchStatus[] = ["programado", "en-vivo", "descanso", "suspendido"];

/** Marcador a partir de los eventos (un autogol suma al rival). */
/** Estados que el servidor considera historial al eliminar un partido. */
export const startedStatuses: MatchStatus[] = ["en-vivo", "descanso", "finalizado"];
/** Ídem al eliminar su equipo o su torneo. */
export const historyStatuses: MatchStatus[] = [...startedStatuses, "suspendido"];

export function scoreFromEvents(match: Match, events: MatchEvent[]) {
  let home = 0,
    away = 0;
  for (const e of events) {
    if (e.matchId !== match.id) continue;
    if (e.type !== "gol" && e.type !== "autogol") continue;
    // Un gol suma a su equipo; un autogol, al rival.
    const forHome = (e.teamId === match.homeId) === (e.type === "gol");
    if (forHome) home++;
    else away++;
  }
  return { home, away };
}

/** Devuelve el partido con el marcador sincronizado con sus eventos y su estado. */
export function withSyncedScore(match: Match, events: MatchEvent[]): Match {
  if (!withScore.includes(match.status))
    return { ...match, homeGoals: undefined, awayGoals: undefined };
  const s = scoreFromEvents(match, events);
  return { ...match, homeGoals: s.home, awayGoals: s.away };
}

/** Ganador de un partido finalizado (undefined si empató sin penales). */
export function winnerOf(m: Match): string | undefined {
  if (m.status !== "finalizado" || m.homeGoals === undefined || m.awayGoals === undefined)
    return undefined;
  if (m.homeGoals !== m.awayGoals) return m.homeGoals > m.awayGoals ? m.homeId : m.awayId;
  if (m.homePenalties === undefined || m.awayPenalties === undefined) return undefined;
  if (m.homePenalties === m.awayPenalties) return undefined;
  return m.homePenalties > m.awayPenalties ? m.homeId : m.awayId;
}

/** Nombre de la ronda eliminatoria según la cantidad de partidos de esa ronda. */
export function knockoutRoundName(matchesInRound: number, round: number) {
  return (
    {
      1: "Final",
      2: "Semifinal",
      4: "Cuartos de final",
      8: "Octavos de final",
      16: "Dieciseisavos",
    }[matchesInRound] ?? `Ronda ${round}`
  );
}

const groupLetter = (g: number) => String.fromCharCode(65 + g);
export const groupName = (g: number) => `Grupo ${groupLetter(g)}`;

/** Etiqueta de jornada/ronda para mostrar. */
export function roundLabel(m: Match, all: Match[]) {
  if (m.stage === "eliminatoria") {
    const n = all.filter(
      (x) => x.tournamentId === m.tournamentId && x.stage === "eliminatoria" && x.round === m.round,
    ).length;
    return knockoutRoundName(n, m.round);
  }
  if (m.stage === "grupo" && m.group !== undefined)
    return `${groupName(m.group)} · Fecha ${m.round}`;
  return `Fecha ${m.round}`;
}

// ---------- Estados ----------

export const nextMatchStatuses: Record<MatchStatus, MatchStatus[]> = {
  programado: ["en-vivo", "suspendido", "cancelado"],
  "en-vivo": ["descanso", "finalizado", "suspendido"],
  descanso: ["en-vivo", "suspendido"],
  suspendido: ["programado", "cancelado"],
  finalizado: ["en-vivo"],
  cancelado: [],
};

export function matchTransitionLabel(from: MatchStatus, to: MatchStatus) {
  if (from === "descanso" && to === "en-vivo") return "Reanudar";
  if (from === "finalizado" && to === "en-vivo") return "Reabrir partido";
  if (from === "suspendido" && to === "programado") return "Reprogramar";
  return {
    programado: "Programar",
    "en-vivo": "Iniciar partido",
    descanso: "Descanso",
    finalizado: "Finalizar partido",
    suspendido: "Suspender",
    cancelado: "Cancelar partido",
  }[to];
}

/** Motivo por el que el partido no puede pasar al estado indicado. */
export function matchTransitionError(
  m: Match,
  to: MatchStatus,
  ctx: { tournament: Tournament | undefined; matches: Match[]; today: string },
): string | undefined {
  if (!nextMatchStatuses[m.status].includes(to)) return "Ese cambio de estado no está permitido.";
  const t = ctx.tournament;
  if (to === "en-vivo" || to === "finalizado") {
    if (!t || t.status !== "en-curso") return "El torneo debe estar en curso.";
    if (m.date > ctx.today) return "El partido está programado para una fecha futura.";
    if (m.homeSquad.length < MIN_SQUAD || m.awaySquad.length < MIN_SQUAD)
      return `Cada equipo necesita al menos ${MIN_SQUAD} convocados.`;
  }
  if (to === "finalizado") {
    const knockout = m.stage === "eliminatoria";
    const tie = m.homeGoals === m.awayGoals;
    if (knockout && tie) {
      if (m.homePenalties === undefined || m.awayPenalties === undefined)
        return "Partido eliminatorio empatado: registra el resultado de los penales.";
      if (m.homePenalties === m.awayPenalties) return "Los penales no pueden terminar empatados.";
    }
  }
  if (m.status === "finalizado" && to === "en-vivo" && m.stage === "eliminatoria") {
    const later = ctx.matches.some(
      (x) => x.tournamentId === m.tournamentId && x.stage === "eliminatoria" && x.round > m.round,
    );
    if (later) return "No se puede reabrir: ya se generó la ronda siguiente.";
  }
  return undefined;
}

// ---------- Convocatoria y eventos ----------

export const eventsOpen = (m: Match) => m.status === "en-vivo" || m.status === "descanso";

/** Valida la convocatoria de un equipo para el partido. */
export function squadError(
  m: Match,
  side: "home" | "away",
  playerIds: string[],
  players: Player[],
  events: MatchEvent[],
): string | undefined {
  if (m.status === "finalizado" || m.status === "cancelado")
    return "La convocatoria no se puede modificar en un partido finalizado o cancelado.";
  const teamId = side === "home" ? m.homeId : m.awayId;
  for (const id of playerIds) {
    const p = players.find((x) => x.id === id);
    if (!p || p.teamId !== teamId) return "Solo se pueden convocar jugadores del propio equipo.";
    if (p.status === "suspendido" && !(side === "home" ? m.homeSquad : m.awaySquad).includes(id))
      return `${p.firstName} ${p.lastName} está suspendido.`;
  }
  const removed = (side === "home" ? m.homeSquad : m.awaySquad).filter(
    (id) => !playerIds.includes(id),
  );
  const withEvents = removed.find((id) =>
    events.some(
      (e) =>
        e.matchId === m.id && (e.playerId === id || e.assistPlayerId === id || e.playerInId === id),
    ),
  );
  if (withEvents) return "No se puede quitar a un jugador que ya tiene eventos en este partido.";
  return undefined;
}

export type EventInput = Omit<MatchEvent, "id" | "matchId">;

/** Valida un evento: jugadores convocados del equipo indicado, minuto válido y coherencia de tarjetas. */
export function eventErrors(
  m: Match,
  e: EventInput,
  events: MatchEvent[],
): Partial<Record<keyof EventInput, string>> {
  const err: Partial<Record<keyof EventInput, string>> = {};
  if (!eventsOpen(m)) {
    err.type = "Solo se registran eventos con el partido en juego o en descanso.";
    return err;
  }
  if (e.teamId !== m.homeId && e.teamId !== m.awayId) err.teamId = "Elige uno de los dos equipos.";
  const squad = e.teamId === m.homeId ? m.homeSquad : m.awaySquad;
  if (!Number.isInteger(e.minute) || e.minute < 1 || e.minute > MAX_MINUTE)
    err.minute = `Minuto entre 1 y ${MAX_MINUTE}.`;
  if (!e.playerId) err.playerId = "Selecciona un jugador.";
  else if (!squad.includes(e.playerId))
    err.playerId = "El jugador no está convocado por ese equipo.";
  const own = events.filter((x) => x.matchId === m.id);
  if (e.playerId && !err.playerId) {
    const red = own.find((x) => x.playerId === e.playerId && x.type === "roja");
    if (red && e.minute >= red.minute) err.playerId = `Fue expulsado en el minuto ${red.minute}.`;
    if (e.type === "roja" && red) err.type = "El jugador ya tiene tarjeta roja.";
    if (
      e.type === "amarilla" &&
      own.filter((x) => x.playerId === e.playerId && x.type === "amarilla").length >= 2
    )
      err.type = "El jugador ya tiene dos amarillas.";
    if (
      e.type === "sustitucion" &&
      own.some((x) => x.type === "sustitucion" && x.playerId === e.playerId)
    )
      err.playerId = "Ese jugador ya fue sustituido.";
  }
  if (e.type === "gol" && e.assistPlayerId) {
    if (e.assistPlayerId === e.playerId)
      err.assistPlayerId = "El asistente no puede ser el goleador.";
    else if (!squad.includes(e.assistPlayerId))
      err.assistPlayerId = "El asistente debe estar convocado por el mismo equipo.";
  }
  if (e.type !== "gol" && e.assistPlayerId)
    err.assistPlayerId = "Solo los goles llevan asistencia.";
  if (e.type === "sustitucion") {
    if (!e.playerInId) err.playerInId = "Selecciona el jugador que entra.";
    else if (e.playerInId === e.playerId) err.playerInId = "Debe ser otro jugador.";
    else if (!squad.includes(e.playerInId))
      err.playerInId = "Debe estar convocado por el mismo equipo.";
    else if (own.some((x) => x.type === "sustitucion" && x.playerInId === e.playerInId))
      err.playerInId = "Ese jugador ya ingresó.";
  } else if (e.playerInId) err.playerInId = "Solo las sustituciones llevan jugador que entra.";
  return err;
}

export const eventTypeLabel: Record<MatchEventType, string> = {
  gol: "Gol",
  autogol: "Autogol",
  amarilla: "Tarjeta amarilla",
  roja: "Tarjeta roja",
  sustitucion: "Sustitución",
};
