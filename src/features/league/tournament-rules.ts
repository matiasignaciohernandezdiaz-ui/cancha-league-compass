// Reglas de negocio de los torneos (funciones puras). El backend deberá aplicar las mismas.
import { pendingStatuses } from "./match-rules";
import type { Match, Tournament, TournamentStatus } from "./types";

const isPowerOfTwo = (n: number) => n >= 2 && (n & (n - 1)) === 0;

type FormatInput = Pick<Tournament, "format" | "teamIds" | "groupCount" | "qualifiersPerGroup">;

/** Requisitos de equipos según el formato. Devuelve el motivo si no se cumplen. */
export function formatRuleError(t: FormatInput): string | undefined {
  const n = t.teamIds.length;
  if (t.format === "liga") {
    if (n < 2) return "La liga necesita al menos 2 equipos inscritos.";
    return undefined;
  }
  if (t.format === "eliminacion") {
    if (!isPowerOfTwo(n))
      return `La eliminación directa necesita 2, 4, 8, 16 o 32 equipos (hay ${n}).`;
    return undefined;
  }
  const groups = t.groupCount ?? 0;
  const q = t.qualifiersPerGroup ?? 0;
  if (groups < 2) return "Indica al menos 2 grupos.";
  if (n < groups * 2)
    return `Con ${groups} grupos se necesitan al menos ${groups * 2} equipos (hay ${n}).`;
  if (q < 1 || q >= Math.floor(n / groups))
    return "Los clasificados por grupo deben ser menos que los equipos de cada grupo.";
  if (!isPowerOfTwo(groups * q))
    return `Los clasificados totales (${groups * q}) deben ser 2, 4, 8 o 16 para armar la eliminatoria.`;
  return undefined;
}

/** Texto con las reglas del formato, para mostrar en el perfil. */
export function formatRules(t: FormatInput): string {
  if (t.format === "liga")
    return "Todos contra todos. Victoria 3 pts, empate 1, derrota 0. Desempate: puntos, diferencia de goles, goles a favor.";
  if (t.format === "eliminacion")
    return "Llaves a partido único; el ganador avanza. Requiere 2, 4, 8, 16 o 32 equipos.";
  return `Fase de grupos (${t.groupCount ?? "—"} grupos, todos contra todos dentro del grupo) y clasifican ${t.qualifiersPerGroup ?? "—"} por grupo a una eliminatoria directa.`;
}

/** Cambios de estado permitidos. */
export const nextStatuses: Record<TournamentStatus, TournamentStatus[]> = {
  borrador: ["inscripciones", "en-curso"],
  inscripciones: ["borrador", "en-curso"],
  "en-curso": ["finalizado"],
  finalizado: ["archivado", "en-curso"],
  archivado: ["finalizado"],
};

/** Texto del botón para pasar de `from` a `to`. */
export function transitionLabel(from: TournamentStatus, to: TournamentStatus): string {
  if (from === "finalizado" && to === "en-curso") return "Reabrir torneo";
  if (from === "archivado") return "Desarchivar";
  return {
    borrador: "Volver a borrador",
    inscripciones: "Abrir inscripciones",
    "en-curso": "Activar torneo",
    finalizado: "Finalizar torneo",
    archivado: "Archivar",
  }[to];
}

/** Mensaje de confirmación tras el cambio de estado. */
export const transitionDone: Record<TournamentStatus, string> = {
  borrador: "Torneo devuelto a borrador",
  inscripciones: "Inscripciones abiertas",
  "en-curso": "Torneo activado",
  finalizado: "Torneo finalizado",
  archivado: "Torneo archivado",
};

const pending = (matches: Match[], tournamentId: string) =>
  matches.filter((m) => m.tournamentId === tournamentId && pendingStatuses.includes(m.status))
    .length;

/** Motivo por el que no se puede pasar al estado indicado (o undefined si se puede). */
export function transitionError(
  t: Tournament,
  to: TournamentStatus,
  matches: Match[],
): string | undefined {
  if (!nextStatuses[t.status].includes(to)) return "Ese cambio de estado no está permitido.";
  if (to === "en-curso") return formatRuleError(t);
  if (to === "finalizado" && t.status === "en-curso") {
    const n = pending(matches, t.id);
    if (n > 0) return `Quedan ${n} partido${n === 1 ? "" : "s"} sin finalizar.`;
  }
  if ((to === "borrador" || to === "inscripciones") && matches.some((m) => m.tournamentId === t.id))
    return "El torneo ya tiene partidos.";
  return undefined;
}

/** Las inscripciones solo se modifican antes de activar el torneo. */
export const inscriptionsOpen = (t: Tournament) =>
  t.status === "borrador" || t.status === "inscripciones";

/** Motivo por el que no se puede inscribir/retirar un equipo (o undefined si se puede). */
export function inscriptionError(
  t: Tournament,
  teamId: string,
  enroll: boolean,
  matches: Match[],
): string | undefined {
  if (!inscriptionsOpen(t))
    return "Las inscripciones solo se modifican en torneos en borrador o con inscripciones abiertas.";
  if (enroll && t.teamIds.includes(teamId)) return "El equipo ya está inscrito.";
  if (!enroll && !t.teamIds.includes(teamId)) return "El equipo no está inscrito.";
  if (
    !enroll &&
    matches.some((m) => m.tournamentId === t.id && (m.homeId === teamId || m.awayId === teamId))
  )
    return "No se puede retirar: el equipo ya tiene partidos en este torneo.";
  return undefined;
}

/** Los datos del formato solo se cambian mientras el torneo no esté activo ni tenga partidos. */
export const formatLocked = (t: Tournament | undefined, matches: Match[]) =>
  !!t && (!inscriptionsOpen(t) || matches.some((m) => m.tournamentId === t.id));
