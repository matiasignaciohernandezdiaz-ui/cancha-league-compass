import { createFileRoute, Link } from "@tanstack/react-router";
import { CalendarDays, Plus, Shield, Trophy, Users } from "lucide-react";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/common/PageHeader";
import { Panel } from "@/components/common/Panel";
import { StatCard } from "@/components/common/StatCard";
import { ActivityChart } from "@/components/common/LazyCharts";
import { MatchLink } from "@/features/matches/components/MatchLink";
import { StandingsPreview } from "@/components/dashboard/StandingsPreview";
import { TopScorers } from "@/components/dashboard/TopScorers";
import { useLeague } from "@/features/league/store";
import { useCan, useVisibleMatches, useVisibleTournaments } from "@/features/auth/useCan";
import {
  currentRound,
  mainTournament,
  recentResults,
  upcomingMatches,
} from "@/features/league/selectors";
import { isBusy, useDashboardSummary, useMatchesAvailable } from "@/features/league/server-data";
import { ServerNotice } from "@/components/common/ServerNotice";

const MATCHES_PENDING = "Los partidos aún no están disponibles.";

export const Route = createFileRoute("/")({
  head: () => ({
    meta: [
      { title: "Panel principal · CANCHAPRO AI" },
      {
        name: "description",
        content: "Resumen de tu liga: equipos, jugadores, torneos, partidos y resultados.",
      },
      { property: "og:title", content: "Panel principal · CANCHAPRO AI" },
      {
        property: "og:description",
        content: "Resumen de tu liga: equipos, jugadores, torneos, partidos y resultados.",
      },
    ],
  }),
  component: Dashboard,
});

function Dashboard() {
  // Solo datos de torneos visibles para el rol (los borradores no son públicos).
  const tournaments = useVisibleTournaments();
  const matches = useVisibleMatches();
  const league = { ...useLeague(), tournaments, matches };
  const canDo = useCan();
  const dashboard = useDashboardSummary();
  const stats = isBusy(dashboard) ? undefined : dashboard.summary;
  const matchesAvailable = useMatchesAvailable();
  const upcoming = upcomingMatches(league.matches, 4);
  const results = recentResults(league.matches, 3);
  const main = mainTournament(league.tournaments);
  const round = main ? currentRound(main, league.matches) : undefined;
  const summary = main ? ` ${round ? `Fecha ${round} del ` : ""}Torneo ${main.name}.` : "";
  const empty = (text: string) => (
    <p className="py-10 text-center text-sm text-muted-foreground">{text}</p>
  );
  return (
    <div className="mx-auto max-w-7xl">
      <div className="relative mb-6 overflow-hidden rounded-3xl border border-border bg-hero p-6 md:p-8">
        <div className="pitch-lines absolute inset-0 opacity-60" />
        <div className="relative">
          <PageHeader
            eyebrow="Liga Amateur Metropolitana"
            title="Panel principal"
            description={`Todo lo que pasa en tu liga, en un vistazo.${summary}`}
            actions={
              <>
                <Button asChild variant="outline" className="rounded-xl border-border bg-card/60">
                  <Link to="/partidos">
                    <CalendarDays /> Calendario
                  </Link>
                </Button>
                {canDo("match.schedule") && (
                  <Button asChild className="rounded-xl font-bold shadow-glow">
                    <Link to="/partidos">
                      <Plus /> Nuevo partido
                    </Link>
                  </Button>
                )}
              </>
            }
          />
        </div>
      </div>

      <ServerNotice state={dashboard} />
      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <StatCard
          label="Equipos"
          value={stats?.teams ?? "—"}
          {...(stats ? { delta: `${stats.activeTeams} activos` } : {})}
          icon={Shield}
        />
        <StatCard
          label="Jugadores registrados"
          value={stats?.players ?? "—"}
          {...(stats ? { delta: `En ${stats.teams} equipos` } : {})}
          icon={Users}
          tone="secondary"
        />
        <StatCard
          label="Torneos activos"
          value={stats?.activeTournaments ?? "—"}
          {...(stats
            ? { delta: stats.activeTournamentNames.join(" · ") || "Sin torneos en curso" }
            : {})}
          icon={Trophy}
        />
        <StatCard
          label="Partidos disputados"
          value={stats?.matchesPlayed ?? "—"}
          {...(stats ? { delta: `${stats.goals} goles anotados` } : {})}
          icon={CalendarDays}
          tone="secondary"
        />
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <Panel
          title="Actividad semanal"
          className="lg:col-span-2"
          action={
            <div className="flex gap-3 text-xs text-muted-foreground">
              <span className="flex items-center gap-1.5">
                <span className="h-2 w-2 rounded-full bg-primary" />
                Goles
              </span>
              <span className="flex items-center gap-1.5">
                <span className="h-2 w-2 rounded-full bg-secondary" />
                Partidos
              </span>
            </div>
          }
        >
          {matchesAvailable ? <ActivityChart /> : empty(MATCHES_PENDING)}
        </Panel>
        <Panel
          title="Clasificación"
          action={
            <Link
              to="/clasificacion"
              className="text-xs font-semibold text-primary hover:underline"
            >
              Ver tabla
            </Link>
          }
        >
          <StandingsPreview />
        </Panel>
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <Panel
          title="Próximos encuentros"
          action={
            <Link to="/partidos" className="text-xs font-semibold text-primary hover:underline">
              Ver todos
            </Link>
          }
        >
          <div className="space-y-3">
            {upcoming.length
              ? upcoming.map((m) => <MatchLink key={m.id} match={m} />)
              : empty(matchesAvailable ? "No hay partidos programados." : MATCHES_PENDING)}
          </div>
        </Panel>
        <Panel title="Últimos resultados">
          <div className="space-y-3">
            {results.length
              ? results.map((m) => <MatchLink key={m.id} match={m} />)
              : empty(matchesAvailable ? "Aún no hay resultados." : MATCHES_PENDING)}
          </div>
        </Panel>
        <Panel
          title="Goleadores"
          action={
            <Link to="/estadisticas" className="text-xs font-semibold text-primary hover:underline">
              Estadísticas
            </Link>
          }
        >
          <TopScorers />
        </Panel>
      </div>
    </div>
  );
}
