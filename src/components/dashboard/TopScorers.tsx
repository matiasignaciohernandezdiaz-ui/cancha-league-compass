import { useLeague } from "@/features/league/store";
import { leaders } from "@/features/league/selectors";
import { useStatsData } from "@/features/league/server-data";
import { LeaderList } from "@/features/stats/LeaderList";
import { ServerNotice } from "@/components/common/ServerNotice";

const ALL = { tournamentId: "todos", seasonId: "todas" } as const;

export function TopScorers() {
  const { players } = useLeague();
  const stats = useStatsData(ALL);
  if (stats.error || stats.loading) return <ServerNotice state={stats} />;
  return (
    <LeaderList
      rows={leaders(players, stats.players, "goals", 4)}
      empty="Aún no hay goles registrados."
    />
  );
}
