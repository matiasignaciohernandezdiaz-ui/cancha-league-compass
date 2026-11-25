import { formatRuleError } from "./tournament-rules";
import type { Errors, Match, Player, Season, Tournament } from "./types";

/** Compara nombres sin mayúsculas, espacios extremos ni tildes. */
export const norm = (s: string) =>
  s
    .trim()
    .toLocaleLowerCase("es")
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "");

/** Quita el error de un campo (se usa al corregirlo, sin esperar a reenviar el formulario). */
export function withoutError<E extends object>(errors: E, key: PropertyKey): E {
  if (!(key in errors)) return errors;
  const next = { ...errors } as Record<PropertyKey, unknown>;
  delete next[key];
  return next as E;
}

/** Edad cumplida en una fecha (ambas ISO yyyy-mm-dd). NaN si la fecha no es válida. */
export function ageOn(birthDate: string, today: string): number {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(birthDate);
  const t = /^(\d{4})-(\d{2})-(\d{2})$/.exec(today);
  if (!m || !t || Number.isNaN(new Date(birthDate + "T12:00:00").getTime())) return NaN;
  const age = Number(t[1]) - Number(m[1]);
  return t[2]! + t[3]! < m[2]! + m[3]! ? age - 1 : age;
}

export function validatePlayer(
  p: Omit<Player, "id">,
  all: Player[],
  editingId?: string,
  today?: string,
): Errors<Player> {
  const e: Errors<Player> = {};
  if (!p.firstName.trim()) e.firstName = "El nombre es obligatorio.";
  else if (p.firstName.trim().length > 40) e.firstName = "Máximo 40 caracteres.";
  if (!p.lastName.trim()) e.lastName = "El apellido es obligatorio.";
  else if (p.lastName.trim().length > 40) e.lastName = "Máximo 40 caracteres.";
  if (p.nationality.trim().length > 40) e.nationality = "Máximo 40 caracteres.";
  if (p.birthDate) {
    const age = ageOn(p.birthDate, today ?? new Date().toISOString().slice(0, 10));
    if (Number.isNaN(age)) e.birthDate = "Fecha no válida.";
    else if (age < 5) e.birthDate = "La fecha de nacimiento no es válida (edad mínima 5 años).";
    else if (age > 80) e.birthDate = "Revisa la fecha de nacimiento.";
  }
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
  else if (t.name.trim().length > 60) e.name = "Máximo 60 caracteres.";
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
  if (t.description.length > 300) e.description = "Máximo 300 caracteres.";
  if (t.format === "grupos") {
    const g = t.groupCount,
      q = t.qualifiersPerGroup;
    if (g === undefined || !Number.isInteger(g) || g < 2 || g > 8)
      e.groupCount = "Entre 2 y 8 grupos.";
    if (q === undefined || !Number.isInteger(q) || q < 1 || q > 4)
      e.qualifiersPerGroup = "Entre 1 y 4 clasificados por grupo.";
  }
  if (t.status === "en-curso") {
    const rule = formatRuleError(t);
    if (rule) e.teamIds = rule;
  }
  return e;
}

const stageFor: Record<Tournament["format"], Match["stage"][]> = {
  liga: ["liga"],
  eliminacion: ["eliminatoria"],
  grupos: ["grupo", "eliminatoria"],
};

/** Programación de un partido (equipos, etapa, fecha). El marcador sale de los eventos. */
export function validateMatch(
  m: Omit<Match, "id">,
  tournament: Tournament | undefined,
  all: Match[] = [],
  editingId?: string,
): Errors<Match> {
  const e: Errors<Match> = {};
  if (!m.tournamentId || !tournament) e.tournamentId = "Selecciona un torneo.";
  else if (tournament.status !== "en-curso")
    e.tournamentId = "Solo se programan partidos en torneos en curso.";
  if (!m.homeId) e.homeId = "Selecciona el equipo local.";
  if (!m.awayId) e.awayId = "Selecciona el equipo visitante.";
  if (m.homeId && m.homeId === m.awayId)
    e.awayId = "Local y visitante deben ser equipos distintos.";
  if (!Number.isInteger(m.round) || m.round < 1 || m.round > 99)
    e.round = "La fecha o ronda debe ser un número entre 1 y 99.";
  if (m.venue.length > 80) e.venue = "Máximo 80 caracteres.";
  if (!m.date) e.date = "Indica la fecha.";
  if (!m.time) e.time = "Indica el horario.";
  if (tournament) {
    if (m.homeId && !tournament.teamIds.includes(m.homeId))
      e.homeId = "El equipo no está inscrito en el torneo.";
    if (m.awayId && !tournament.teamIds.includes(m.awayId))
      e.awayId = "El equipo no está inscrito en el torneo.";
    if (!stageFor[tournament.format].includes(m.stage))
      e.stage = "La etapa no corresponde al formato del torneo.";
    if (m.stage === "grupo") {
      const group = m.group === undefined ? undefined : tournament.groups?.[m.group];
      if (!group) e.group = "Selecciona un grupo.";
      else if (!e.homeId && !e.awayId && !(group.includes(m.homeId) && group.includes(m.awayId)))
        e.awayId = "Ambos equipos deben pertenecer al grupo.";
    }
    if (m.date && (m.date < tournament.startDate || m.date > tournament.endDate))
      e.date = "La fecha debe estar dentro del periodo del torneo.";
  }
  const others = all.filter((x) => x.id !== editingId && x.status !== "cancelado");
  if (m.homeId && m.awayId && m.stage !== "eliminatoria") {
    const dup = others.some(
      (x) =>
        x.tournamentId === m.tournamentId &&
        x.stage === m.stage &&
        ((x.homeId === m.homeId && x.awayId === m.awayId) ||
          (x.homeId === m.awayId && x.awayId === m.homeId)),
    );
    if (dup) e.awayId = "Ese enfrentamiento ya está programado en esta etapa.";
  }
  if (m.date && !e.homeId && !e.awayId) {
    const busy = [m.homeId, m.awayId].find((id) =>
      others.some((x) => x.date === m.date && (x.homeId === id || x.awayId === id)),
    );
    if (busy) e.date = "Uno de los equipos ya juega ese día.";
  }
  for (const k of ["homePenalties", "awayPenalties"] as const) {
    const v = m[k];
    if (v !== undefined && (!Number.isInteger(v) || v < 0 || v > 30)) e[k] = "Valor no válido.";
  }
  return e;
}
