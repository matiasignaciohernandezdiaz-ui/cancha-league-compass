import { useLeague } from "@/features/league/store";
import { topScorers } from "@/features/league/selectors";

export function TopScorers() {
  const { players, matches, events, getTeam } = useLeague();
  const scorers = topScorers(players, matches, events, 4);
  const max = scorers[0]?.goals ?? 1;
  if (scorers.length === 0)
    return (
      <p className="py-10 text-center text-sm text-muted-foreground">
        Aún no hay goles registrados.
      </p>
    );
  return (
    <div className="space-y-4">
      {scorers.map(({ player: p, goals }) => (
        <div key={p.id}>
          <div className="mb-1.5 flex justify-between text-sm">
            <span className="font-medium">
              {p.firstName} {p.lastName}{" "}
              <span className="text-xs text-muted-foreground">· {getTeam(p.teamId)?.short}</span>
            </span>
            <span className="font-display font-bold text-primary">{goals}</span>
          </div>
          <div className="h-2 overflow-hidden rounded-full bg-surface">
            <div
              className="h-full rounded-full bg-gradient-brand"
              style={{ width: `${(goals / max) * 100}%` }}
            />
          </div>
        </div>
      ))}
    </div>
  );
}
