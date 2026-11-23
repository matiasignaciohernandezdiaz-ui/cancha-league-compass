import type { Match } from "@/features/league/types";

export interface StandingRow {
  teamId: string;
  pj: number;
  g: number;
  e: number;
  p: number;
  gf: number;
  gc: number;
  dg: number;
  pts: number;
  form: ("G" | "E" | "P")[];
}

/** Tabla de posiciones: 3 pts victoria, 1 empate. Desempate: puntos, diferencia, goles a favor. */
export function computeStandings(teamIds: string[], matches: Match[]): StandingRow[] {
  const rows = new Map<string, StandingRow>(
    teamIds.map((id) => [
      id,
      { teamId: id, pj: 0, g: 0, e: 0, p: 0, gf: 0, gc: 0, dg: 0, pts: 0, form: [] },
    ]),
  );
  const played = matches
    .filter(
      (m) => m.status === "finalizado" && m.homeGoals !== undefined && m.awayGoals !== undefined,
    )
    .sort((a, b) => (a.date + a.time).localeCompare(b.date + b.time));
  for (const m of played) {
    const h = rows.get(m.homeId),
      a = rows.get(m.awayId);
    if (!h || !a) continue;
    const hg = m.homeGoals!,
      ag = m.awayGoals!;
    h.pj++;
    a.pj++;
    h.gf += hg;
    h.gc += ag;
    a.gf += ag;
    a.gc += hg;
    if (hg > ag) {
      h.g++;
      a.p++;
      h.form.push("G");
      a.form.push("P");
    } else if (hg < ag) {
      a.g++;
      h.p++;
      a.form.push("G");
      h.form.push("P");
    } else {
      h.e++;
      a.e++;
      h.form.push("E");
      a.form.push("E");
    }
  }
  return [...rows.values()]
    .map((r) => ({ ...r, dg: r.gf - r.gc, pts: r.g * 3 + r.e, form: r.form.slice(-5) }))
    .sort((x, y) => y.pts - x.pts || y.dg - x.dg || y.gf - x.gf);
}
