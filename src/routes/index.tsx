import { createFileRoute, Link } from "@tanstack/react-router";
import { CalendarDays, Plus, Shield, Trophy, Users } from "lucide-react";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/common/PageHeader";
import { Panel } from "@/components/common/Panel";
import { StatCard } from "@/components/common/StatCard";
import { ActivityChart } from "@/components/dashboard/ActivityChart";
import { MatchRow } from "@/components/dashboard/MatchRow";
import { StandingsPreview } from "@/components/dashboard/StandingsPreview";
import { TopScorers } from "@/components/dashboard/TopScorers";
import { dashboardStats, matches } from "@/data/mock";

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
  const upcoming = matches.filter((m) => m.status !== "finalizado");
  const results = matches.filter((m) => m.status === "finalizado");
  return (
    <div className="mx-auto max-w-7xl">
      <div className="relative mb-6 overflow-hidden rounded-3xl border border-border bg-hero p-6 md:p-8">
        <div className="pitch-lines absolute inset-0 opacity-60" />
        <div className="relative">
          <PageHeader
            eyebrow="Liga Amateur Metropolitana"
            title="Panel principal"
            description="Todo lo que pasa en tu liga, en un vistazo. Fecha 11 del Torneo Apertura 2026."
            actions={
              <>
                <Button asChild variant="outline" className="rounded-xl border-border bg-card/60">
                  <Link to="/partidos">
                    <CalendarDays /> Calendario
                  </Link>
                </Button>
                <Button asChild className="rounded-xl font-bold shadow-glow">
                  <Link to="/partidos">
                    <Plus /> Nuevo partido
                  </Link>
                </Button>
              </>
            }
          />
        </div>
      </div>

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <StatCard
          label="Equipos"
          value={dashboardStats.teams}
          delta="+1 esta temporada"
          icon={Shield}
        />
        <StatCard
          label="Jugadores registrados"
          value={dashboardStats.players}
          delta="+8 este mes"
          icon={Users}
          tone="secondary"
        />
        <StatCard
          label="Torneos activos"
          value={dashboardStats.activeTournaments}
          delta="Apertura · Copa Vecinal"
          icon={Trophy}
        />
        <StatCard
          label="Partidos disputados"
          value={dashboardStats.matchesPlayed}
          delta="174 goles anotados"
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
          <ActivityChart />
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
            {upcoming.map((m) => (
              <MatchRow key={m.id} match={m} />
            ))}
          </div>
        </Panel>
        <Panel title="Últimos resultados">
          <div className="space-y-3">
            {results.map((m) => (
              <MatchRow key={m.id} match={m} />
            ))}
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
