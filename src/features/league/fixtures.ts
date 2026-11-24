// Generación de calendarios (funciones puras). Los partidos nuevos nacen "programados", sin resultado.
import { computeStandings } from "@/features/standings/compute";
import { winnerOf } from "./match-rules";
import type { Match, Tournament } from "./types";

export type NewMatch = Omit<Match, "id">;
export type GenResult = { ok: true; matches: NewMatch[] } | { ok: false; error: string };

const DEFAULT_TIME = "16:00";
const DEFAULT_VENUE = "Por definir";

export function addDays(iso: string, days: number) {
  const d = new Date(iso + "T12:00:00");
  d.setDate(d.getDate() + days);
  return d.toISOString().slice(0, 10);
}

/**
 * Todos contra todos (método del círculo). Devuelve jornadas de pares [local, visitante].
 * Con número impar de equipos, uno descansa en cada jornada. La localía se equilibra: en cada cruce
 * es local quien menos veces lo ha sido (a igualdad, quien jugó de visita en su último partido).
 */
export function roundRobin(teamIds: string[]): [string, string][][] {
  const ids: (string | null)[] = teamIds.length % 2 ? [...teamIds, null] : [...teamIds];
  const n = ids.length;
  if (n < 2) return [];
  const homes = new Map<string, number>();
  const lastWasHome = new Map<string, boolean>();
  const fixed = ids[0]!;
  let rest = ids.slice(1);
  const rounds: [string, string][][] = [];
  for (let r = 0; r < n - 1; r++) {
    const arr = [fixed, ...rest];
    const pairs: [string, string][] = [];
    for (let i = 0; i < n / 2; i++) {
      const a = arr[i],
        b = arr[n - 1 - i];
      if (!a || !b) continue; // descanso
      const ha = homes.get(a) ?? 0,
        hb = homes.get(b) ?? 0;
      const aHome =
        ha !== hb
          ? ha < hb
          : lastWasHome.get(a) === lastWasHome.get(b)
            ? r % 2 === 0
            : !lastWasHome.get(a);
      const [home, away] = aHome ? [a, b] : [b, a];
      homes.set(home, (homes.get(home) ?? 0) + 1);
      lastWasHome.set(home, true);
      lastWasHome.set(away, false);
      pairs.push([home, away]);
    }
    rounds.push(pairs);
    rest = [rest[rest.length - 1]!, ...rest.slice(0, -1)];
  }
  return rounds;
}

const base = (t: Tournament, extra: Partial<NewMatch>): NewMatch => ({
  tournamentId: t.id,
  stage: "liga",
  round: 1,
  homeId: "",
  awayId: "",
  date: t.startDate,
  time: DEFAULT_TIME,
  venue: DEFAULT_VENUE,
  status: "programado",
  notes: "",
  homeSquad: [],
  awaySquad: [],
  ...extra,
});

function checkDates(t: Tournament, matches: NewMatch[]): GenResult {
  const last = matches.reduce((d, m) => (m.date > d ? m.date : d), t.startDate);
  if (last > t.endDate)
    return {
      ok: false,
      error: `El calendario termina el ${last}, después del cierre del torneo (${t.endDate}). Amplía las fechas del torneo.`,
    };
  return { ok: true, matches };
}

/** Grupos válidos: cantidad configurada, todos los inscritos una sola vez, ≥2 por grupo, tamaños parejos. */
export function groupsError(t: Tournament, groups: string[][] | undefined): string | undefined {
  if (!groups || groups.length !== (t.groupCount ?? 0))
    return `Asigna los equipos a ${t.groupCount ?? 0} grupos.`;
  const all = groups.flat();
  if (all.length !== t.teamIds.length || new Set(all).size !== all.length)
    return "Cada equipo inscrito debe estar en un solo grupo.";
  if (all.some((id) => !t.teamIds.includes(id))) return "Hay equipos que no están inscritos.";
  const sizes = groups.map((g) => g.length);
  if (Math.min(...sizes) < 2) return "Cada grupo necesita al menos 2 equipos.";
  if (Math.max(...sizes) - Math.min(...sizes) > 1) return "Los grupos deben tener tamaños parejos.";
  return undefined;
}

/** Reparto automático en serpentina según el orden de inscripción. */
export function autoGroups(teamIds: string[], count: number): string[][] {
  const groups: string[][] = Array.from({ length: count }, () => []);
  teamIds.forEach((id, i) => {
    const lap = Math.floor(i / count);
    const pos = i % count;
    groups[lap % 2 === 0 ? pos : count - 1 - pos]!.push(id);
  });
  return groups;
}

/** Tablas de cada grupo con sus partidos. */
export const groupStandings = (t: Tournament, matches: Match[]) =>
  (t.groups ?? []).map((teamIds, g) =>
    computeStandings(
      teamIds,
      matches.filter((m) => m.tournamentId === t.id && m.stage === "grupo" && m.group === g),
    ),
  );

/** Primer calendario del torneo según su formato. */
export function generateSchedule(t: Tournament, existing: Match[]): GenResult {
  if (t.status !== "en-curso")
    return { ok: false, error: "Activa el torneo antes de generar el calendario." };
  const own = existing.filter((m) => m.tournamentId === t.id);
  if (t.format === "liga") {
    if (own.some((m) => m.stage === "liga"))
      return { ok: false, error: "El calendario de liga ya existe." };
    const rounds = roundRobin(t.teamIds);
    return checkDates(
      t,
      rounds.flatMap((pairs, r) =>
        pairs.map(([h, a]) =>
          base(t, { round: r + 1, homeId: h, awayId: a, date: addDays(t.startDate, r * 7) }),
        ),
      ),
    );
  }
  if (t.format === "grupos") {
    const err = groupsError(t, t.groups);
    if (err) return { ok: false, error: err };
    if (own.some((m) => m.stage === "grupo"))
      return { ok: false, error: "La fase de grupos ya fue generada." };
    return checkDates(
      t,
      t.groups!.flatMap((teamIds, g) =>
        roundRobin(teamIds).flatMap((pairs, r) =>
          pairs.map(([h, a]) =>
            base(t, {
              stage: "grupo",
              group: g,
              round: r + 1,
              homeId: h,
              awayId: a,
              date: addDays(t.startDate, r * 7),
            }),
          ),
        ),
      ),
    );
  }
  if (own.some((m) => m.stage === "eliminatoria"))
    return { ok: false, error: "Las llaves ya fueron generadas." };
  return checkDates(t, pairKnockout(t, seedPairs(t.teamIds), 1, t.startDate));
}

/** Cruces de la primera ronda: el primero contra el último, el segundo contra el penúltimo… */
function seedPairs(seeded: string[]): [string, string][] {
  const pairs: [string, string][] = [];
  for (let i = 0; i < seeded.length / 2; i++)
    pairs.push([seeded[i]!, seeded[seeded.length - 1 - i]!]);
  return pairs;
}

const pairKnockout = (t: Tournament, pairs: [string, string][], round: number, date: string) =>
  pairs.map(([h, a]) => base(t, { stage: "eliminatoria", round, homeId: h, awayId: a, date }));

const lastDate = (t: Tournament, own: Match[]) =>
  own.reduce((d, m) => (m.date > d ? m.date : d), t.startDate);

/** Clasificados de grupos ordenados para cruzar (1.º de un grupo contra el peor clasificado de otro). */
function groupQualifiers(t: Tournament, matches: Match[]): string[] {
  const tables = groupStandings(t, matches);
  const q = t.qualifiersPerGroup ?? 1;
  const out: string[] = [];
  for (let pos = 0; pos < q; pos++) for (const table of tables) out.push(table[pos]!.teamId);
  return out;
}

/** Siguiente ronda eliminatoria con los ganadores (o los cruces tras la fase de grupos). */
export function generateNextRound(t: Tournament, existing: Match[]): GenResult {
  if (t.status !== "en-curso") return { ok: false, error: "El torneo debe estar en curso." };
  if (t.format === "liga") return { ok: false, error: "La liga no tiene rondas eliminatorias." };
  const own = existing.filter((m) => m.tournamentId === t.id);
  const ko = own.filter((m) => m.stage === "eliminatoria");
  const next = addDays(lastDate(t, own), 7);

  if (ko.length === 0) {
    if (t.format !== "grupos") return { ok: false, error: "Primero genera las llaves." };
    const group = own.filter((m) => m.stage === "grupo");
    if (group.length === 0) return { ok: false, error: "Primero genera la fase de grupos." };
    const open = group.filter((m) => m.status !== "finalizado" && m.status !== "cancelado").length;
    if (open) return { ok: false, error: `Faltan ${open} partidos de grupos por finalizar.` };
    return checkDates(t, pairKnockout(t, seedPairs(groupQualifiers(t, existing)), 1, next));
  }

  const lastRound = Math.max(...ko.map((m) => m.round));
  const current = ko.filter((m) => m.round === lastRound);
  if (current.length === 1 && winnerOf(current[0]!))
    return { ok: false, error: "La final ya se jugó: el torneo tiene campeón." };
  const winners = current.map(winnerOf);
  if (winners.some((w) => !w))
    return {
      ok: false,
      error: "Todos los partidos de la ronda deben estar finalizados con ganador.",
    };
  const pairs: [string, string][] = [];
  for (let i = 0; i < winners.length; i += 2) pairs.push([winners[i]!, winners[i + 1]!]);
  return checkDates(t, pairKnockout(t, pairs, lastRound + 1, next));
}

/** Campeón: ganador de la final (eliminatorias) o líder de una liga con todos sus partidos finalizados. */
export function championOf(t: Tournament, matches: Match[]): string | undefined {
  const own = matches.filter((m) => m.tournamentId === t.id);
  if (t.format === "liga") {
    if (!own.length || own.some((m) => m.status !== "finalizado" && m.status !== "cancelado"))
      return undefined;
    return computeStandings(t.teamIds, own)[0]?.teamId;
  }
  const ko = own.filter((m) => m.stage === "eliminatoria");
  if (!ko.length) return undefined;
  const last = ko.filter((m) => m.round === Math.max(...ko.map((x) => x.round)));
  return last.length === 1 ? winnerOf(last[0]!) : undefined;
}
