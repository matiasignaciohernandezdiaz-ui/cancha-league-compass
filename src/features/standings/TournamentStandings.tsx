import { Trophy } from "lucide-react";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import { championOf } from "@/features/league/fixtures";
import { useStandings } from "@/features/league/server-data";
import { ServerNotice } from "@/components/common/ServerNotice";
import { groupName, knockoutRoundName } from "@/features/league/match-rules";
import { MatchLink } from "@/features/matches/components/MatchLink";
import type { Tournament } from "@/features/league/types";
import { StandingsTable } from "./StandingsTable";

const subtitle = "mb-2 text-xs font-semibold uppercase tracking-wider text-muted-foreground";
const empty = (text: string) => (
  <p className="py-10 text-center text-sm text-muted-foreground">{text}</p>
);

/** Clasificación según el formato: tabla de liga, tablas por grupo y/o llaves eliminatorias. */
export function TournamentStandings({ tournament: t }: { tournament: Tournament }) {
  const { matches, getTeam } = useLeague();
  const standings = useStandings(t);
  const ko = standings.knockout;
  // Liga: el campeón requiere todos los partidos (modo demo); llaves: el ganador de la final.
  const champion = championOf(t, t.format === "liga" ? matches : ko);
  const championTeam = champion ? getTeam(champion) : undefined;
  if (standings.error || standings.loading) return <ServerNotice state={standings} />;
  const rounds = [...new Set(ko.map((m) => m.round))].sort((a, b) => a - b);

  const bracket = rounds.length ? (
    <div className="space-y-4">
      {rounds.map((r) => {
        const games = ko.filter((m) => m.round === r);
        return (
          <div key={r}>
            <p className={subtitle}>{knockoutRoundName(games.length, r)}</p>
            <div className="grid gap-3 sm:grid-cols-2">
              {games.map((m) => (
                <MatchLink key={m.id} match={m} />
              ))}
            </div>
          </div>
        );
      })}
    </div>
  ) : null;

  return (
    <div className="space-y-5">
      {championTeam && (
        <div className="flex items-center gap-3 rounded-xl bg-surface/50 p-3">
          <Trophy className="h-5 w-5 text-primary" />
          <TeamCrest team={championTeam} size="sm" />
          <p className="text-sm font-semibold">Campeón: {championTeam.name}</p>
        </div>
      )}

      {t.format === "liga" &&
        (t.teamIds.length ? (
          <StandingsTable rows={standings.rows} />
        ) : (
          empty("Inscribe equipos para ver la tabla.")
        ))}

      {t.format === "grupos" &&
        (t.groups?.length ? (
          <div className="space-y-5">
            {standings.groups.map((rows, g) => (
              <div key={g}>
                <p className={subtitle}>
                  {groupName(g)} · clasifican {t.qualifiersPerGroup ?? 1}
                </p>
                <StandingsTable rows={rows} />
              </div>
            ))}
            {bracket && (
              <div>
                <p className="mb-3 text-sm font-bold uppercase tracking-wide">Fase eliminatoria</p>
                {bracket}
              </div>
            )}
          </div>
        ) : (
          empty("Asigna los equipos a los grupos para ver las tablas.")
        ))}

      {t.format === "eliminacion" &&
        (bracket ?? empty("Las llaves aparecerán cuando se generen o programen los partidos."))}
    </div>
  );
}
