import { Link } from "@tanstack/react-router";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import type { StandingRow } from "./compute";

// Tabla de posiciones reutilizable (torneos y, más adelante, el módulo Clasificación).
export function StandingsTable({ rows }: { rows: StandingRow[] }) {
  const { getTeam } = useLeague();
  const cell = "hidden p-3 text-center sm:table-cell";
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-sm">
        <thead className="text-left text-xs uppercase tracking-wider text-muted-foreground">
          <tr className="border-b border-border">
            <th className="p-3">#</th>
            <th className="p-3">Equipo</th>
            <th className="p-3 text-center">PJ</th>
            <th className={cell}>G</th>
            <th className={cell}>E</th>
            <th className={cell}>P</th>
            <th className={cell}>GF</th>
            <th className={cell}>GC</th>
            <th className="p-3 text-center">DG</th>
            <th className="p-3 text-center">Pts</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((r, i) => {
            const t = getTeam(r.teamId);
            return (
              <tr
                key={r.teamId}
                className="border-b border-border last:border-0 hover:bg-surface/40"
              >
                <td
                  className={`p-3 font-display text-lg font-bold ${i < 3 ? "text-primary" : "text-muted-foreground"}`}
                >
                  {i + 1}
                </td>
                <td className="p-3">
                  {t ? (
                    <Link
                      to="/equipos/$teamId"
                      params={{ teamId: t.id }}
                      className="flex items-center gap-3"
                    >
                      <TeamCrest team={t} size="sm" />
                      <span className="truncate font-semibold">{t.name}</span>
                    </Link>
                  ) : (
                    "—"
                  )}
                </td>
                <td className="p-3 text-center">{r.pj}</td>
                <td className={cell}>{r.g}</td>
                <td className={cell}>{r.e}</td>
                <td className={cell}>{r.p}</td>
                <td className={cell}>{r.gf}</td>
                <td className={cell}>{r.gc}</td>
                <td className="p-3 text-center">{r.dg > 0 ? `+${r.dg}` : r.dg}</td>
                <td className="p-3 text-center font-display text-lg font-extrabold">{r.pts}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
