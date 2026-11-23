import type { Errors, Match, Player, Season, Tournament } from "./types";

/** Compara nombres sin mayúsculas, espacios extremos ni tildes. */
export const norm = (s: string) =>
  s
    .trim()
    .toLocaleLowerCase("es")
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "");

export function validatePlayer(
  p: Omit<Player, "id">,
  all: Player[],
  editingId?: string,
): Errors<Player> {
  const e: Errors<Player> = {};
  if (!p.firstName.trim()) e.firstName = "El nombre es obligatorio.";
  if (!p.lastName.trim()) e.lastName = "El apellido es obligatorio.";
  if (!p.teamId) e.teamId = "Selecciona un equipo.";
  if (!Number.isInteger(p.number) || p.number < 1 || p.number > 99)
    e.number = "El número debe estar entre 1 y 99.";
  else if (all.some((x) => x.id !== editingId && x.teamId === p.teamId && x.number === p.number))
    e.number = "Ese número ya está ocupado en el equipo.";
  return e;
}

export function validateSeason(
  s: Omit<Season, "id">,
  all: Season[],
  editingId?: string,
): Errors<Season> {
  const e: Errors<Season> = {};
  if (!s.name.trim()) e.name = "El nombre es obligatorio.";
  else if (all.some((x) => x.id !== editingId && norm(x.name) === norm(s.name)))
    e.name = "Ya existe una temporada con ese nombre.";
  if (!s.startDate) e.startDate = "Indica la fecha de inicio.";
  if (!s.endDate) e.endDate = "Indica la fecha de término.";
  else if (s.startDate && s.endDate < s.startDate)
    e.endDate = "La fecha de término debe ser posterior al inicio.";
  return e;
}

export function validateTournament(
  t: Omit<Tournament, "id">,
  all: Tournament[],
  editingId?: string,
): Errors<Tournament> {
  const e: Errors<Tournament> = {};
  if (!t.name.trim()) e.name = "El nombre es obligatorio.";
  else if (
    all.some(
      (x) => x.id !== editingId && x.seasonId === t.seasonId && norm(x.name) === norm(t.name),
    )
  )
    e.name = "Ya existe un torneo con ese nombre en la temporada.";
  if (!t.seasonId) e.seasonId = "Selecciona una temporada.";
  if (!t.startDate) e.startDate = "Indica la fecha de inicio.";
  if (!t.endDate) e.endDate = "Indica la fecha de término.";
  else if (t.startDate && t.endDate < t.startDate)
    e.endDate = "La fecha de término debe ser posterior al inicio.";
  if (t.status === "en-curso" && t.teamIds.length < 2)
    e.teamIds = "Un torneo en curso necesita al menos 2 equipos inscritos.";
  return e;
}

export function validateMatch(
  m: Omit<Match, "id">,
  tournament: Tournament | undefined,
): Errors<Match> {
  const e: Errors<Match> = {};
  if (!m.tournamentId || !tournament) e.tournamentId = "Selecciona un torneo.";
  if (!m.homeId) e.homeId = "Selecciona el equipo local.";
  if (!m.awayId) e.awayId = "Selecciona el equipo visitante.";
  if (m.homeId && m.homeId === m.awayId)
    e.awayId = "Local y visitante deben ser equipos distintos.";
  if (tournament) {
    if (m.homeId && !tournament.teamIds.includes(m.homeId))
      e.homeId = "El equipo no está inscrito en el torneo.";
    if (m.awayId && !tournament.teamIds.includes(m.awayId))
      e.awayId = "El equipo no está inscrito en el torneo.";
  }
  if (!m.date) e.date = "Indica la fecha.";
  if (!m.time) e.time = "Indica el horario.";
  if (m.status === "finalizado" && (m.homeGoals === undefined || m.awayGoals === undefined))
    e.status = "Un partido finalizado necesita marcador.";
  if ((m.homeGoals ?? 0) < 0 || (m.awayGoals ?? 0) < 0)
    e.homeGoals = "Los goles no pueden ser negativos.";
  return e;
}
