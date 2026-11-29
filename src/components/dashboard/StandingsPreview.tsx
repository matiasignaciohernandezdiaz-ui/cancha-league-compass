import { TeamCrest } from "@/components/common/TeamCrest";
import { ServerNotice } from "@/components/common/ServerNotice";
import { useLeague } from "@/features/league/store";
import { mainTournament } from "@/features/league/selectors";
import { useStandings } from "@/features/league/server-data";
import { useVisibleTournaments } from "@/features/auth/useCan";

export function StandingsPreview() {
  const { getTeam } = useLeague();
  const tournament = mainTournament(useVisibleTournaments());
  const standings = useStandings(tournament);
  if (standings.error || standings.loading) return <ServerNotice state={standings} />;
  const rows = (standings.rows.length ? standings.rows : (standings.groups[0] ?? [])).slice(0, 5);
  if (rows.length === 0)
    return (
      <p className="py-10 text-center text-sm text-muted-foreground">No hay un torneo en curso.</p>
    );
  return (
    <div className="space-y-1.5">
      {rows.map((s, i) => {
        const t = getTeam(s.teamId);
        if (!t) return null;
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
            <span className="w-8 text-right font-display text-lg font-extrabold">{s.pts}</span>
          </div>
        );
      })}
    </div>
  );
}
