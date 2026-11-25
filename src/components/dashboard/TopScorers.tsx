import { useLeague } from "@/features/league/store";
import { topScorers } from "@/features/league/selectors";
import { LeaderList } from "@/features/stats/LeaderList";
import { useVisibleMatches } from "@/features/auth/useCan";

export function TopScorers() {
  const { players, events } = useLeague();
  const matches = useVisibleMatches();
  const rows = topScorers(players, matches, events, 4).map((x) => ({
    player: x.player,
    value: x.goals,
  }));
  return <LeaderList rows={rows} empty="Aún no hay goles registrados." />;
}
