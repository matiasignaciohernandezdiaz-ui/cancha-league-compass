import type { PillTone } from "@/components/common/Pill";
import type {
  MatchStatus,
  PlayerStatus,
  SeasonStatus,
  TournamentFormat,
  TournamentStatus,
} from "./types";
type L<K extends string> = Record<K, { label: string; tone: PillTone }>;
export const playerStatus: L<PlayerStatus> = {
  activo: { label: "Activo", tone: "primary" },
  lesionado: { label: "Lesionado", tone: "warning" },
  suspendido: { label: "Suspendido", tone: "danger" },
};
export const seasonStatus: L<SeasonStatus> = {
  planificada: { label: "Planificada", tone: "secondary" },
  "en-curso": { label: "En curso", tone: "primary" },
  finalizada: { label: "Finalizada", tone: "muted" },
};
export const tournamentStatus: L<TournamentStatus> = {
  borrador: { label: "Borrador", tone: "muted" },
  inscripciones: { label: "Inscripciones", tone: "secondary" },
  "en-curso": { label: "En curso", tone: "primary" },
  finalizado: { label: "Finalizado", tone: "muted" },
  archivado: { label: "Archivado", tone: "muted" },
};
export const matchStatus: L<MatchStatus> = {
  programado: { label: "Programado", tone: "secondary" },
  "en-vivo": { label: "En juego", tone: "danger" },
  descanso: { label: "Descanso", tone: "warning" },
  finalizado: { label: "Finalizado", tone: "primary" },
  suspendido: { label: "Suspendido", tone: "warning" },
  cancelado: { label: "Cancelado", tone: "muted" },
};
export const formatLabel: Record<TournamentFormat, string> = {
  liga: "Liga (todos contra todos)",
  eliminacion: "Eliminación directa",
  grupos: "Grupos + eliminatoria",
};
export const options = <K extends string>(m: Record<K, { label: string }>) =>
  (Object.keys(m) as K[]).map((value) => ({ value, label: m[value].label }));
export const fmtDate = (iso: string) =>
  iso
    ? new Date(iso + "T12:00:00").toLocaleDateString("es-CL", {
        day: "2-digit",
        month: "short",
        year: "numeric",
      })
    : "—";
export const fmtDay = (iso: string) =>
  new Date(iso + "T12:00:00").toLocaleDateString("es-CL", {
    weekday: "long",
    day: "2-digit",
    month: "long",
  });
