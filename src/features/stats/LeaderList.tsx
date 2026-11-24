import { Link } from "@tanstack/react-router";
import { useLeague } from "@/features/league/store";
import type { Player } from "@/features/league/types";

/** Ranking con barras (mismo diseño que los goleadores del Panel principal). */
export function LeaderList({
  rows,
  empty,
}: {
  rows: { player: Player; value: number }[];
  empty: string;
}) {
  const { getTeam } = useLeague();
  const max = rows[0]?.value ?? 1;
  if (rows.length === 0)
    return <p className="py-10 text-center text-sm text-muted-foreground">{empty}</p>;
  return (
    <div className="space-y-4">
      {rows.map(({ player: p, value }) => (
        <div key={p.id}>
          <div className="mb-1.5 flex justify-between text-sm">
            <Link
              to="/jugadores/$playerId"
              params={{ playerId: p.id }}
              className="font-medium hover:underline"
            >
              {p.firstName} {p.lastName}{" "}
              <span className="text-xs text-muted-foreground">· {getTeam(p.teamId)?.short}</span>
            </Link>
            <span className="font-display font-bold text-primary">{value}</span>
          </div>
          <div className="h-2 overflow-hidden rounded-full bg-surface">
            <div
              className="h-full rounded-full bg-gradient-brand"
              style={{ width: `${(value / max) * 100}%` }}
            />
          </div>
        </div>
      ))}
    </div>
  );
}
