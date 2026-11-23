import { points, standings, teamById } from "@/data/mock";
import { TeamCrest } from "@/components/common/TeamCrest";

export function StandingsPreview() {
  return (
    <div className="space-y-1.5">
      {standings.slice(0, 5).map((s, i) => {
        const t = teamById(s.teamId);
        return (
          <div
            key={s.teamId}
            className="flex items-center gap-3 rounded-lg px-2 py-2 hover:bg-surface/60"
          >
            <span
              className={`w-5 font-display text-lg font-bold ${i < 3 ? "text-primary" : "text-muted-foreground"}`}
            >
              {i + 1}
            </span>
            <TeamCrest team={t} size="sm" />
            <span className="flex-1 truncate text-sm font-medium">{t.name}</span>
            <span className="text-xs text-muted-foreground">{s.pj} PJ</span>
            <span className="w-8 text-right font-display text-lg font-extrabold">{points(s)}</span>
          </div>
        );
      })}
    </div>
  );
}
