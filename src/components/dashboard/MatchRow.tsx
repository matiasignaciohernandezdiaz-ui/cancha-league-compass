import type { Match } from "@/features/league/types";
import { useLeague } from "@/features/league/store";
import { TeamCrest } from "@/components/common/TeamCrest";
import { StatusBadge } from "@/components/common/StatusBadge";
import { formatDate } from "@/components/common/format";

const missingTeam = { short: "—", color: "var(--muted)", name: "Equipo eliminado" };

export function MatchRow({ match }: { match: Match }) {
  const { getTeam } = useLeague();
  const played = match.homeGoals !== undefined;
  const sides = [
    { key: "home", team: getTeam(match.homeId) ?? missingTeam, goals: match.homeGoals },
    { key: "away", team: getTeam(match.awayId) ?? missingTeam, goals: match.awayGoals },
  ];
  return (
    <div className="rounded-xl border border-border bg-surface/50 p-3 transition-colors hover:bg-surface">
      <div className="mb-2.5 flex items-center justify-between gap-2 text-[11px] text-muted-foreground">
        <span className="truncate">
          {formatDate(match.date)} · {match.time} · {match.venue}
        </span>
        <StatusBadge status={match.status} />
      </div>
      <div className="space-y-2">
        {sides.map(({ key, team, goals }) => (
          <div key={key} className="flex items-center gap-2.5">
            <TeamCrest team={team} size="sm" />
            <span className="flex-1 truncate text-sm font-semibold">{team.name}</span>
            <span className="font-display text-xl font-extrabold tabular-nums">
              {played ? goals : "–"}
            </span>
          </div>
        ))}
      </div>
    </div>
  );
}
