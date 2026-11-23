import { teamById, topScorers } from "@/data/mock";
export function TopScorers() {
  const max = topScorers[0]?.goals ?? 1;
  return (
    <div className="space-y-4">
      {topScorers.map((p) => (
        <div key={p.name}>
          <div className="mb-1.5 flex justify-between text-sm">
            <span className="font-medium">
              {p.name}{" "}
              <span className="text-xs text-muted-foreground">· {teamById(p.teamId).short}</span>
            </span>
            <span className="font-display font-bold text-primary">{p.goals}</span>
          </div>
          <div className="h-2 overflow-hidden rounded-full bg-surface">
            <div
              className="h-full rounded-full bg-gradient-brand"
              style={{ width: `${(p.goals / max) * 100}%` }}
            />
          </div>
        </div>
      ))}
    </div>
  );
}
