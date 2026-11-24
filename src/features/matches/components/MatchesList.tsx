import { useMemo, useState } from "react";
import { CalendarX2, LayoutGrid, List, Plus, Search } from "lucide-react";
import { Link } from "@tanstack/react-router";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { PageHeader } from "@/components/common/PageHeader";
import { StatusBadge } from "@/components/common/StatusBadge";
import { TeamCrest } from "@/components/common/TeamCrest";
import { formatDate } from "@/components/common/format";
import { useLeague, useLookups } from "@/features/league/store";
import { filterMatches, type MatchFilter, type MatchView } from "@/features/league/selectors";
import { roundLabel } from "@/features/league/match-rules";
import type { Match } from "@/features/league/types";
import { useCan, useVisibleTournaments } from "@/features/auth/useCan";
import { MatchLink } from "./MatchLink";
import { MatchFormDialog } from "./MatchFormDialog";
import { DeleteMatchDialog } from "./DeleteMatchDialog";

const views: { value: MatchView; label: string }[] = [
  { value: "proximos", label: "Próximos" },
  { value: "jugados", label: "Jugados" },
  { value: "suspendidos", label: "Suspendidos" },
  { value: "todos", label: "Todos" },
];
const noFilter: MatchFilter = {
  q: "",
  view: "proximos",
  tournamentId: "todos",
  seasonId: "todas",
  teamId: "todos",
  date: "",
};

export function MatchesList() {
  const { matches: allMatches, teams, seasons, getTeam } = useLeague();
  const tournaments = useVisibleTournaments();
  const visibleIds = new Set(tournaments.map((t) => t.id));
  const matches = allMatches.filter((m) => visibleIds.has(m.tournamentId));
  const schedule = useCan()("match.schedule");
  const { tournament } = useLookups();
  const [filter, setFilter] = useState<MatchFilter>(noFilter);
  const [layout, setLayout] = useState<"grid" | "table">("grid");
  const [formOpen, setFormOpen] = useState(false);
  const [deleting, setDeleting] = useState<Match | null>(null);
  const filtered = useMemo(
    () => filterMatches(matches, filter, { tournaments, teams }),
    [matches, filter, tournaments, teams],
  );
  const set = <K extends keyof MatchFilter>(k: K, v: MatchFilter[K]) =>
    setFilter((f) => ({ ...f, [k]: v }));
  const caption = (m: Match) =>
    `${tournament(m.tournamentId)?.name ?? "—"} · ${roundLabel(m, matches)}`;
  const upcoming = matches.filter((m) =>
    ["programado", "en-vivo", "descanso"].includes(m.status),
  ).length;
  const played = matches.filter((m) => m.status === "finalizado").length;

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Liga"
        title="Partidos"
        description={`${matches.length} partidos · ${played} jugados · ${upcoming} por jugar.`}
        actions={
          schedule && (
            <Button onClick={() => setFormOpen(true)} className="rounded-xl font-bold shadow-glow">
              <Plus /> Programar partido
            </Button>
          )
        }
      />

      <div className="mb-5 flex flex-col gap-3 rounded-2xl border border-border bg-card p-3">
        <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
          <div className="relative flex-1">
            <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              value={filter.q}
              onChange={(e) => set("q", e.target.value)}
              placeholder="Buscar por equipo o sede…"
              className="pl-9"
              aria-label="Buscar partido"
            />
          </div>
          <div className="flex gap-2">
            <div className="flex flex-1 rounded-lg border border-border p-0.5" role="tablist">
              {views.map((v) => (
                <Button
                  key={v.value}
                  size="sm"
                  role="tab"
                  aria-selected={filter.view === v.value}
                  variant={filter.view === v.value ? "secondary" : "ghost"}
                  className="h-8 flex-1 px-2.5"
                  onClick={() => set("view", v.value)}
                >
                  {v.label}
                </Button>
              ))}
            </div>
            <div className="hidden rounded-lg border border-border p-0.5 sm:flex">
              <Button
                size="icon"
                variant={layout === "grid" ? "secondary" : "ghost"}
                className="h-8 w-8"
                onClick={() => setLayout("grid")}
                aria-label="Vista tarjetas"
              >
                <LayoutGrid />
              </Button>
              <Button
                size="icon"
                variant={layout === "table" ? "secondary" : "ghost"}
                className="h-8 w-8"
                onClick={() => setLayout("table")}
                aria-label="Vista tabla"
              >
                <List />
              </Button>
            </div>
          </div>
        </div>
        <div className="grid grid-cols-1 gap-2 sm:grid-cols-2 xl:grid-cols-4">
          <Select value={filter.tournamentId} onValueChange={(v) => set("tournamentId", v)}>
            <SelectTrigger className="w-full" aria-label="Filtrar por torneo">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="todos">Todos los torneos</SelectItem>
              {tournaments.map((t) => (
                <SelectItem key={t.id} value={t.id}>
                  {t.name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <Select value={filter.seasonId} onValueChange={(v) => set("seasonId", v)}>
            <SelectTrigger className="w-full" aria-label="Filtrar por temporada">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="todas">Todas las temporadas</SelectItem>
              {seasons.map((s) => (
                <SelectItem key={s.id} value={s.id}>
                  {s.name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <Select value={filter.teamId} onValueChange={(v) => set("teamId", v)}>
            <SelectTrigger className="w-full" aria-label="Filtrar por equipo">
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
          <Input
            type="date"
            value={filter.date}
            onChange={(e) => set("date", e.target.value)}
            aria-label="Filtrar por fecha"
          />
        </div>
      </div>

      {filtered.length === 0 ? (
        <div className="pitch-lines flex flex-col items-center rounded-2xl border border-dashed border-border bg-card py-16 text-center">
          <CalendarX2 className="h-12 w-12 text-muted-foreground" />
          <h2 className="mt-4 text-2xl font-bold uppercase">
            {matches.length ? "Sin resultados" : "Aún no hay partidos"}
          </h2>
          <p className="mt-1 text-sm text-muted-foreground">
            {matches.length
              ? "Prueba con otra vista, búsqueda o filtros."
              : "Programa un partido o genera el calendario desde un torneo."}
          </p>
          {matches.length ? (
            <Button variant="outline" className="mt-5" onClick={() => setFilter(noFilter)}>
              Limpiar filtros
            </Button>
          ) : (
            <Button asChild className="mt-5 font-bold">
              <Link to="/torneos">Ir a torneos</Link>
            </Button>
          )}
        </div>
      ) : layout === "grid" ? (
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {filtered.map((m) => (
            <MatchLink key={m.id} match={m} caption={caption(m)} />
          ))}
        </div>
      ) : (
        <div className="overflow-x-auto rounded-2xl border border-border bg-card">
          <table className="w-full text-sm">
            <thead className="text-left text-xs uppercase tracking-wider text-muted-foreground">
              <tr className="border-b border-border">
                <th className="p-4">Fecha</th>
                <th className="p-4">Torneo</th>
                <th className="p-4">Partido</th>
                <th className="p-4">Sede</th>
                <th className="p-4">Estado</th>
                <th className="p-4 text-right">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {filtered.map((m) => {
                const h = getTeam(m.homeId),
                  a = getTeam(m.awayId);
                const score = m.homeGoals === undefined ? "vs" : `${m.homeGoals} - ${m.awayGoals}`;
                return (
                  <tr
                    key={m.id}
                    className="border-b border-border last:border-0 hover:bg-surface/40"
                  >
                    <td className="whitespace-nowrap p-4 text-muted-foreground">
                      {formatDate(m.date)} · {m.time}
                    </td>
                    <td className="p-4 text-muted-foreground">{caption(m)}</td>
                    <td className="p-4">
                      <div className="flex items-center gap-2 whitespace-nowrap">
                        {h && <TeamCrest team={h} size="sm" />}
                        <span className="font-semibold">{h?.short ?? "—"}</span>
                        <span className="px-1 font-display text-lg font-extrabold">{score}</span>
                        <span className="font-semibold">{a?.short ?? "—"}</span>
                        {a && <TeamCrest team={a} size="sm" />}
                      </div>
                    </td>
                    <td className="p-4 text-muted-foreground">{m.venue || "—"}</td>
                    <td className="p-4">
                      <StatusBadge status={m.status} />
                    </td>
                    <td className="p-4">
                      <div className="flex justify-end gap-1">
                        <Button asChild size="sm" variant="ghost">
                          <Link to="/partidos/$matchId" params={{ matchId: m.id }}>
                            Ver
                          </Link>
                        </Button>
                        {schedule && (
                          <Button
                            size="sm"
                            variant="ghost"
                            className="text-destructive hover:text-destructive"
                            onClick={() => setDeleting(m)}
                          >
                            Eliminar
                          </Button>
                        )}
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}

      <MatchFormDialog
        open={formOpen}
        onOpenChange={setFormOpen}
        defaultTournamentId={filter.tournamentId === "todos" ? undefined : filter.tournamentId}
      />
      <DeleteMatchDialog match={deleting} onOpenChange={(o) => !o && setDeleting(null)} />
    </div>
  );
}
