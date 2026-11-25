import { useMemo, useState } from "react";
import { Link } from "@tanstack/react-router";
import { CalendarDays, Goal, ShieldCheck, Square } from "lucide-react";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { PageHeader } from "@/components/common/PageHeader";
import { Panel } from "@/components/common/Panel";
import { StatCard } from "@/components/common/StatCard";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import {
  isPlayed,
  leaders,
  scopeMatches,
  statsByPlayer,
  statsOf,
  teamPerformance,
  type StatsScope,
} from "@/features/league/selectors";
import { useVisibleTournaments } from "@/features/auth/useCan";
import { LeaderList } from "./LeaderList";
import { ScopeFilter } from "./ScopeFilter";
import { TeamGoalsChart } from "@/components/common/LazyCharts";

const th = "p-3 text-center";
const hide = "hidden p-3 text-center sm:table-cell";

/** Módulo Estadísticas: todo se calcula desde partidos finalizados, convocatorias y eventos. */
export function StatsPage() {
  const { teams, players, matches: allMatches, events, getTeam, currentUser } = useLeague();
  const tournaments = useVisibleTournaments();
  const visibleIds = new Set(tournaments.map((t) => t.id));
  const matches = allMatches.filter((m) => visibleIds.has(m.tournamentId));
  const pref = currentUser?.preferences.defaultTournamentId;
  const [scope, setScope] = useState<StatsScope>(() => ({
    tournamentId: pref && visibleIds.has(pref) ? pref : "todos",
    seasonId: "todas",
  }));
  const [teamId, setTeamId] = useState("todos");

  const scoped = useMemo(
    () => scopeMatches(matches, tournaments, scope),
    [matches, tournaments, scope],
  );
  const stats = useMemo(() => statsByPlayer(scoped, events), [scoped, events]);
  const perf = useMemo(() => teamPerformance(teams, scoped, events), [teams, scoped, events]);
  const played = scoped.filter(isPlayed);
  const goals = played.reduce((n, m) => n + m.homeGoals! + m.awayGoals!, 0);
  const yellow = perf.reduce((n, r) => n + r.yellow, 0);
  const red = perf.reduce((n, r) => n + r.red, 0);
  const cleanSheets = perf.reduce((n, r) => n + r.cleanSheets, 0);
  const individual = players
    .filter((p) => (teamId === "todos" || p.teamId === teamId) && statsOf(stats, p.id).matches > 0)
    .map((p) => ({ p, s: statsOf(stats, p.id) }))
    .sort(
      (a, b) =>
        b.s.goals - a.s.goals ||
        b.s.assists - a.s.assists ||
        a.p.lastName.localeCompare(b.p.lastName, "es"),
    );

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Competición"
        title="Estadísticas"
        description="Rendimiento de equipos y jugadores calculado con los partidos finalizados."
      />
      <ScopeFilter value={scope} onChange={setScope} />

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <StatCard
          label="Partidos jugados"
          value={played.length}
          delta={`${goals} goles`}
          icon={CalendarDays}
        />
        <StatCard
          label="Promedio de goles"
          value={played.length ? (goals / played.length).toFixed(2) : "0"}
          delta="por partido"
          icon={Goal}
          tone="secondary"
        />
        <StatCard
          label="Tarjetas"
          value={yellow + red}
          delta={`${yellow} amarillas · ${red} rojas`}
          icon={Square}
        />
        <StatCard
          label="Vallas invictas"
          value={cleanSheets}
          delta="partidos sin goles en contra"
          icon={ShieldCheck}
          tone="secondary"
        />
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <Panel
          title="Goles a favor y en contra"
          className="min-w-0 lg:col-span-2"
          action={
            <div className="flex gap-3 text-xs text-muted-foreground">
              <span className="flex items-center gap-1.5">
                <span className="h-2 w-2 rounded-full bg-primary" />A favor
              </span>
              <span className="flex items-center gap-1.5">
                <span className="h-2 w-2 rounded-full bg-secondary" />
                En contra
              </span>
            </div>
          }
        >
          <TeamGoalsChart rows={perf} />
        </Panel>
        <Panel title="Goleadores">
          <LeaderList
            rows={leaders(players, stats, "goals", 5)}
            empty="Aún no hay goles registrados."
          />
        </Panel>
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <Panel title="Rendimiento de equipos" className="min-w-0 lg:col-span-2">
          {perf.length === 0 ? (
            <p className="py-10 text-center text-sm text-muted-foreground">
              No hay partidos finalizados en este alcance.
            </p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="text-left text-xs uppercase tracking-wider text-muted-foreground">
                  <tr className="border-b border-border">
                    <th className="p-3">Equipo</th>
                    <th className={th}>PJ</th>
                    <th className={hide}>G</th>
                    <th className={hide}>E</th>
                    <th className={hide}>P</th>
                    <th className={th}>GF</th>
                    <th className={th}>GC</th>
                    <th className={hide}>% Vict.</th>
                    <th className={hide}>Invicta</th>
                    <th className={th}>Tarj.</th>
                  </tr>
                </thead>
                <tbody>
                  {[...perf]
                    .sort((a, b) => b.winRate - a.winRate || b.gf - a.gf)
                    .map((r) => {
                      const t = getTeam(r.teamId);
                      return (
                        <tr
                          key={r.teamId}
                          className="border-b border-border last:border-0 hover:bg-surface/40"
                        >
                          <td className="p-3">
                            {t && (
                              <Link
                                to="/equipos/$teamId"
                                params={{ teamId: t.id }}
                                className="flex items-center gap-3"
                              >
                                <TeamCrest team={t} size="sm" />
                                <span className="truncate font-semibold">{t.name}</span>
                              </Link>
                            )}
                          </td>
                          <td className={th}>{r.pj}</td>
                          <td className={hide}>{r.g}</td>
                          <td className={hide}>{r.e}</td>
                          <td className={hide}>{r.p}</td>
                          <td className={th}>{r.gf}</td>
                          <td className={th}>{r.gc}</td>
                          <td className={hide}>{r.winRate}%</td>
                          <td className={hide}>{r.cleanSheets}</td>
                          <td className={th}>
                            {r.yellow}/{r.red}
                          </td>
                        </tr>
                      );
                    })}
                </tbody>
              </table>
            </div>
          )}
        </Panel>
        <Panel title="Asistencias">
          <LeaderList
            rows={leaders(players, stats, "assists", 5)}
            empty="Aún no hay asistencias registradas."
          />
        </Panel>
      </div>

      <Panel
        title="Estadísticas individuales"
        className="mt-6 min-w-0"
        action={
          <Select value={teamId} onValueChange={setTeamId}>
            <SelectTrigger className="w-44" aria-label="Filtrar por equipo">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="todos">Todos los equipos</SelectItem>
              {teams.map((t) => (
                <SelectItem key={t.id} value={t.id}>
                  {t.name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        }
      >
        {individual.length === 0 ? (
          <p className="py-10 text-center text-sm text-muted-foreground">
            Ningún jugador ha disputado partidos en este alcance.
          </p>
        ) : (
          <div className="max-h-[32rem] overflow-auto">
            <table className="w-full text-sm">
              <thead className="text-left text-xs uppercase tracking-wider text-muted-foreground">
                <tr className="border-b border-border">
                  <th className="p-3">Jugador</th>
                  <th className={hide}>Equipo</th>
                  <th className={th}>PJ</th>
                  <th className={th}>G</th>
                  <th className={th}>A</th>
                  <th className={th}>TA</th>
                  <th className={th}>TR</th>
                </tr>
              </thead>
              <tbody>
                {individual.map(({ p, s }) => (
                  <tr
                    key={p.id}
                    className="border-b border-border last:border-0 hover:bg-surface/40"
                  >
                    <td className="p-3">
                      <Link
                        to="/jugadores/$playerId"
                        params={{ playerId: p.id }}
                        className="font-semibold hover:underline"
                      >
                        {p.firstName} {p.lastName}
                      </Link>
                    </td>
                    <td className={hide}>{getTeam(p.teamId)?.short ?? "—"}</td>
                    <td className={th}>{s.matches}</td>
                    <td className={`${th} font-display text-base font-bold text-primary`}>
                      {s.goals}
                    </td>
                    <td className={th}>{s.assists}</td>
                    <td className={th}>{s.yellow}</td>
                    <td className={th}>{s.red}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>
    </div>
  );
}
