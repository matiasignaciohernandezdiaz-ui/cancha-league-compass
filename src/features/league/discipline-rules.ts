// Reglas de disciplina (funciones puras). Las sanciones automáticas se calculan, no se guardan.
import type {
  Errors,
  Fine,
  Match,
  MatchEvent,
  Player,
  Sanction,
  TeamRecord,
  Tournament,
} from "./types";

/** Cada cuántas amarillas acumuladas en un torneo corresponde 1 partido de suspensión. */
export const YELLOW_LIMIT = 5;

/** Sanción mostrada en Disciplina: automática (calculada desde eventos) o manual (guardada). */
export interface SanctionRecord {
  id: string;
  kind: "automatica" | "manual";
  playerId: string;
  /** Equipo con el que el jugador recibió la sanción. */
  teamId?: string | undefined;
  tournamentId: string;
  matchId?: string | undefined;
  matches: number;
  reason: string;
  date: string;
}

const byDate = (a: Match, b: Match) => (a.date + a.time).localeCompare(b.date + b.time);

/**
 * Sanciones automáticas desde partidos finalizados: roja = 1 partido;
 * cada YELLOW_LIMIT amarillas de un jugador en un mismo torneo = 1 partido.
 */
export function autoSanctions(matches: Match[], events: MatchEvent[]): SanctionRecord[] {
  const out: SanctionRecord[] = [];
  const yellows = new Map<string, number>(); // clave: torneo|jugador
  for (const m of matches.filter((x) => x.status === "finalizado").sort(byDate)) {
    const own = events.filter((e) => e.matchId === m.id).sort((a, b) => a.minute - b.minute);
    for (const e of own) {
      if (e.type === "roja")
        out.push({
          id: `auto-roja-${e.id}`,
          kind: "automatica",
          playerId: e.playerId,
          teamId: e.teamId,
          tournamentId: m.tournamentId,
          matchId: m.id,
          matches: 1,
          reason: "Tarjeta roja",
          date: m.date,
        });
      if (e.type === "amarilla") {
        const key = `${m.tournamentId}|${e.playerId}`;
        const n = (yellows.get(key) ?? 0) + 1;
        yellows.set(key, n);
        if (n % YELLOW_LIMIT === 0)
          out.push({
            id: `auto-amarillas-${e.id}`,
            kind: "automatica",
            playerId: e.playerId,
            teamId: e.teamId,
            tournamentId: m.tournamentId,
            matchId: m.id,
            matches: 1,
            reason: `${n} amarillas acumuladas`,
            date: m.date,
          });
      }
    }
  }
  return out;
}

export const manualRecords = (sanctions: Sanction[]): SanctionRecord[] =>
  sanctions.map((s) => ({ ...s, kind: "manual" as const }));

/**
 * Partidos cumplidos (informativo): partidos finalizados, en el torneo de la sanción y posteriores
 * a ella, del equipo con el que el jugador fue sancionado. Si después cambia de equipo, el historial
 * no se altera. (Datos antiguos sin equipo: se usa el equipo actual.)
 */
export function sanctionProgress(s: SanctionRecord, matches: Match[], players: Player[]) {
  const teamId = s.teamId ?? players.find((p) => p.id === s.playerId)?.teamId;
  const origin = matches.find((m) => m.id === s.matchId);
  const after = (m: Match) =>
    origin ? (m.date + m.time).localeCompare(origin.date + origin.time) > 0 : m.date > s.date;
  const served = teamId
    ? matches.filter(
        (m) =>
          m.tournamentId === s.tournamentId &&
          m.status === "finalizado" &&
          (m.homeId === teamId || m.awayId === teamId) &&
          after(m),
      ).length
    : 0;
  const done = Math.min(served, s.matches);
  return { served: done, remaining: s.matches - done, completed: done >= s.matches };
}

export function validateSanction(
  s: Omit<Sanction, "id">,
  ctx: { players: Player[]; tournaments: Tournament[] },
): Errors<Sanction> {
  const e: Errors<Sanction> = {};
  const p = ctx.players.find((x) => x.id === s.playerId);
  const t = ctx.tournaments.find((x) => x.id === s.tournamentId);
  if (!p) e.playerId = "Selecciona un jugador.";
  if (!t) e.tournamentId = "Selecciona un torneo.";
  else if (p && !t.teamIds.includes(s.teamId ?? p.teamId))
    e.tournamentId = "El equipo del jugador no está inscrito en ese torneo.";
  if (!Number.isInteger(s.matches) || s.matches < 1 || s.matches > 20)
    e.matches = "Entre 1 y 20 partidos.";
  if (!s.reason.trim()) e.reason = "Indica el motivo.";
  else if (s.reason.trim().length > 120) e.reason = "Máximo 120 caracteres.";
  if (!s.date) e.date = "Indica la fecha.";
  return e;
}

export const MAX_FINE = 10_000_000;

export function validateFine(
  f: Omit<Fine, "id">,
  ctx: { players: Player[]; teams: TeamRecord[] },
): Errors<Fine> {
  const e: Errors<Fine> = {};
  const hasPlayer = !!f.playerId,
    hasTeam = !!f.teamId;
  if (hasPlayer === hasTeam) e.playerId = "Elige un jugador o un equipo.";
  else if (hasPlayer && !ctx.players.some((p) => p.id === f.playerId))
    e.playerId = "Selecciona un jugador.";
  else if (hasTeam && !ctx.teams.some((t) => t.id === f.teamId)) e.teamId = "Selecciona un equipo.";
  if (!Number.isInteger(f.amount) || f.amount < 1 || f.amount > MAX_FINE)
    e.amount = "Monto entero entre $1 y $10.000.000.";
  if (!f.reason.trim()) e.reason = "Indica el motivo.";
  else if (f.reason.trim().length > 120) e.reason = "Máximo 120 caracteres.";
  if (!f.date) e.date = "Indica la fecha.";
  return e;
}

export const formatCLP = (n: number) =>
  n.toLocaleString("es-CL", { style: "currency", currency: "CLP", maximumFractionDigits: 0 });
