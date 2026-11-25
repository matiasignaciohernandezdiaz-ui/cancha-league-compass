// Notificaciones DERIVADAS del estado de la liga (no se guardan ni se inventan): cada una sale de un
// dato real y tiene un id estable (tipo:entidad), así no se duplican y se pueden marcar como leídas.
import { autoSanctions, formatCLP, manualRecords, sanctionProgress } from "./discipline-rules";
import { can, visibleTournament, type Actor } from "./permissions";
import type { Fine, Match, MatchEvent, Player, Sanction, TeamRecord, Tournament } from "./types";

export type NotificationKind = "arbitro" | "cerrar" | "proximo" | "multa" | "sancion";

export interface AppNotification {
  id: string;
  kind: NotificationKind;
  title: string;
  description: string;
  date: string; // yyyy-mm-dd, para ordenar
  matchId?: string | undefined; // destino: centro del partido; si no, Disciplina
}

export interface NotificationData {
  matches: Match[];
  tournaments: Tournament[];
  teams: TeamRecord[];
  players: Player[];
  events: MatchEvent[];
  sanctions: Sanction[];
  fines: Fine[];
}

/** Días hacia adelante que cuentan como "próximo partido". */
export const UPCOMING_DAYS = 7;

const addDays = (iso: string, n: number) => {
  const d = new Date(iso + "T12:00:00");
  d.setDate(d.getDate() + n);
  return d.toISOString().slice(0, 10);
};

export function notificationsFor(
  actor: Actor,
  data: NotificationData,
  today: string,
): AppNotification[] {
  const out = new Map<string, AppNotification>();
  const add = (n: AppNotification) => {
    if (!out.has(n.id)) out.set(n.id, n);
  };
  const user = actor.user;
  const roles = actor.roles;
  const visible = new Set(
    data.tournaments.filter((t) => visibleTournament(actor, t)).map((t) => t.id),
  );
  const team = (id: string) => data.teams.find((t) => t.id === id)?.name ?? "Equipo eliminado";
  const label = (m: Match) => `${team(m.homeId)} vs ${team(m.awayId)}`;
  const matches = data.matches.filter((m) => visible.has(m.tournamentId));
  const isReferee = roles.includes("arbitro") && !!user;
  const ownTeam = roles.includes("delegado") ? user?.teamId : undefined;
  const staff = can(actor, "match.schedule");

  // Árbitro: partidos asignados aún abiertos.
  if (isReferee)
    for (const m of matches)
      if (m.refereeId === user!.id && m.status !== "finalizado" && m.status !== "cancelado")
        add({
          id: `arbitro:${m.id}`,
          kind: "arbitro",
          title: "Partido asignado",
          description: `${label(m)} · ${m.date} ${m.time}`,
          date: m.date,
          matchId: m.id,
        });

  // Organización: partidos programados cuya fecha ya pasó (pendientes de jugar o cerrar).
  if (staff)
    for (const m of matches)
      if (m.status === "programado" && m.date < today)
        add({
          id: `cerrar:${m.id}`,
          kind: "cerrar",
          title: "Partido con fecha vencida",
          description: `${label(m)} sigue programado (${m.date}).`,
          date: m.date,
          matchId: m.id,
        });

  // Próximos partidos: el delegado ve solo los de su equipo; el resto, todos los públicos.
  const limit = addDays(today, UPCOMING_DAYS);
  for (const m of matches) {
    if (m.status !== "programado" || m.date < today || m.date > limit) continue;
    if (
      roles.includes("delegado") &&
      !staff &&
      !isReferee &&
      m.homeId !== ownTeam &&
      m.awayId !== ownTeam
    )
      continue;
    if (out.has(`arbitro:${m.id}`)) continue; // ya notificado como asignado
    add({
      id: `proximo:${m.id}`,
      kind: "proximo",
      title: "Próximo partido",
      description: `${label(m)} · ${m.date} ${m.time}`,
      date: m.date,
      matchId: m.id,
    });
  }

  // Multas pendientes que el usuario puede ver.
  const fineTeam = (f: Fine) => f.teamId ?? data.players.find((p) => p.id === f.playerId)?.teamId;
  for (const f of data.fines)
    if (f.status === "pendiente" && can(actor, "fines.view", { teamId: fineTeam(f) })) {
      const p = data.players.find((x) => x.id === f.playerId);
      add({
        id: `multa:${f.id}`,
        kind: "multa",
        title: "Multa pendiente",
        description: `${p ? `${p.firstName} ${p.lastName}` : team(f.teamId ?? "")} · ${formatCLP(f.amount)}`,
        date: f.date,
      });
    }

  // Sanciones por cumplir: organización (todas) y delegado (las de su equipo).
  if (can(actor, "discipline.manage") || ownTeam) {
    const records = [...autoSanctions(data.matches, data.events), ...manualRecords(data.sanctions)];
    for (const s of records) {
      if (!visible.has(s.tournamentId)) continue;
      const teamId = s.teamId ?? data.players.find((p) => p.id === s.playerId)?.teamId;
      if (!can(actor, "discipline.manage") && teamId !== ownTeam) continue;
      if (sanctionProgress(s, data.matches, data.players).completed) continue;
      const p = data.players.find((x) => x.id === s.playerId);
      add({
        id: `sancion:${s.id}`,
        kind: "sancion",
        title: "Sanción por cumplir",
        description: `${p ? `${p.firstName} ${p.lastName}` : "Jugador"} · ${s.reason}`,
        date: s.date,
      });
    }
  }

  return [...out.values()].sort((a, b) => b.date.localeCompare(a.date));
}
