import { useMemo, useState } from "react";
import { CalendarRange, LayoutGrid, List, Plus, Search, Trophy } from "lucide-react";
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
import { useLeague, useLookups } from "@/features/league/store";
import {
  filterTournaments,
  tournamentStats,
  type TournamentFilter,
} from "@/features/league/selectors";
import { fmtDate, formatLabel, options, tournamentStatus } from "@/features/league/labels";
import type { Tournament, TournamentFormat } from "@/features/league/types";
import { useCan, useVisibleTournaments } from "@/features/auth/useCan";
import { TournamentCard } from "./TournamentCard";
import { SeasonsDialog } from "./SeasonsDialog";
import { TournamentFormDialog } from "./TournamentFormDialog";
import { DeleteTournamentDialog } from "./DeleteTournamentDialog";
import { TournamentBadge, TournamentStatusBadge } from "./TournamentBits";

const noFilter: TournamentFilter = { q: "", seasonId: "todas", format: "todos", status: "todos" };

export function TournamentsList() {
  const { seasons, matches } = useLeague();
  const tournaments = useVisibleTournaments();
  const manage = useCan()("competition.manage");
  const { season } = useLookups();
  const [filter, setFilter] = useState<TournamentFilter>(noFilter);
  const [view, setView] = useState<"grid" | "table">("grid");
  const [formOpen, setFormOpen] = useState(false);
  const [seasonsOpen, setSeasonsOpen] = useState(false);
  const [editing, setEditing] = useState<Tournament | undefined>();
  const [deleting, setDeleting] = useState<Tournament | null>(null);

  const filtered = useMemo(() => filterTournaments(tournaments, filter), [tournaments, filter]);
  const set = <K extends keyof TournamentFilter>(k: K, v: TournamentFilter[K]) =>
    setFilter((f) => ({ ...f, [k]: v }));
  const active = tournaments.filter((t) => t.status === "en-curso").length;

  const openCreate = () => {
    setEditing(undefined);
    setFormOpen(true);
  };
  const openEdit = (t: Tournament) => {
    setEditing(t);
    setFormOpen(true);
  };

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Liga"
        title="Torneos"
        description={`${tournaments.length} torneos registrados · ${active} en curso.`}
        actions={
          manage && (
            <>
              <Button
                variant="outline"
                className="rounded-xl border-border bg-card/60"
                onClick={() => setSeasonsOpen(true)}
              >
                <CalendarRange /> Temporadas
              </Button>
              <Button
                onClick={openCreate}
                disabled={seasons.length === 0}
                className="rounded-xl font-bold shadow-glow"
              >
                <Plus /> Crear torneo
              </Button>
            </>
          )
        }
      />

      <div className="mb-5 flex flex-col gap-3 rounded-2xl border border-border bg-card p-3 xl:flex-row xl:items-center">
        <div className="relative flex-1">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={filter.q}
            onChange={(e) => set("q", e.target.value)}
            placeholder="Buscar por nombre…"
            className="pl-9"
            aria-label="Buscar torneo por nombre"
          />
        </div>
        <div className="flex gap-2">
          <div className="grid flex-1 grid-cols-1 gap-2 sm:grid-cols-3 xl:flex xl:flex-none">
            <Select value={filter.seasonId} onValueChange={(v) => set("seasonId", v)}>
              <SelectTrigger className="w-full xl:w-44" aria-label="Filtrar por temporada">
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
            <Select
              value={filter.format}
              onValueChange={(v) => set("format", v as TournamentFilter["format"])}
            >
              <SelectTrigger className="w-full xl:w-44" aria-label="Filtrar por formato">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="todos">Todos los formatos</SelectItem>
                {(Object.keys(formatLabel) as TournamentFormat[]).map((f) => (
                  <SelectItem key={f} value={f}>
                    {formatLabel[f]}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            <Select
              value={filter.status}
              onValueChange={(v) => set("status", v as TournamentFilter["status"])}
            >
              <SelectTrigger className="w-full xl:w-44" aria-label="Filtrar por estado">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="todos">Todos los estados</SelectItem>
                {options(tournamentStatus).map((o) => (
                  <SelectItem key={o.value} value={o.value}>
                    {o.label}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
          <div className="hidden rounded-lg border border-border p-0.5 sm:flex">
            <Button
              size="icon"
              variant={view === "grid" ? "secondary" : "ghost"}
              className="h-8 w-8"
              onClick={() => setView("grid")}
              aria-label="Vista tarjetas"
            >
              <LayoutGrid />
            </Button>
            <Button
              size="icon"
              variant={view === "table" ? "secondary" : "ghost"}
              className="h-8 w-8"
              onClick={() => setView("table")}
              aria-label="Vista tabla"
            >
              <List />
            </Button>
          </div>
        </div>
      </div>

      {filtered.length === 0 ? (
        <div className="pitch-lines flex flex-col items-center rounded-2xl border border-dashed border-border bg-card py-16 text-center">
          <Trophy className="h-12 w-12 text-muted-foreground" />
          <h2 className="mt-4 text-2xl font-bold uppercase">
            {tournaments.length ? "Sin resultados" : "Aún no hay torneos"}
          </h2>
          <p className="mt-1 text-sm text-muted-foreground">
            {tournaments.length
              ? "Prueba con otra búsqueda o filtros."
              : "Crea el primer torneo de tu liga."}
          </p>
          {tournaments.length ? (
            <Button variant="outline" className="mt-5" onClick={() => setFilter(noFilter)}>
              Limpiar filtros
            </Button>
          ) : (
            manage && (
              <Button className="mt-5 font-bold" onClick={openCreate}>
                <Plus /> Crear torneo
              </Button>
            )
          )}
        </div>
      ) : view === "grid" ? (
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {filtered.map((t) => {
            const s = tournamentStats(matches, t.id);
            return (
              <TournamentCard
                key={t.id}
                tournament={t}
                seasonName={season(t.seasonId)?.name ?? "Sin temporada"}
                played={s.played}
                total={s.total}
                {...(manage && { onEdit: () => openEdit(t), onDelete: () => setDeleting(t) })}
              />
            );
          })}
        </div>
      ) : (
        <div className="overflow-x-auto rounded-2xl border border-border bg-card">
          <table className="w-full text-sm">
            <thead className="text-left text-xs uppercase tracking-wider text-muted-foreground">
              <tr className="border-b border-border">
                <th className="p-4">Torneo</th>
                <th className="p-4">Temporada</th>
                <th className="p-4">Formato</th>
                <th className="p-4">Equipos</th>
                <th className="p-4">Fechas</th>
                <th className="p-4">Estado</th>
                <th className="p-4 text-right">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {filtered.map((t) => (
                <tr key={t.id} className="border-b border-border last:border-0 hover:bg-surface/40">
                  <td className="p-4">
                    <div className="flex items-center gap-3">
                      <TournamentBadge tournament={t} size="sm" />
                      <span className="font-semibold">{t.name}</span>
                    </div>
                  </td>
                  <td className="p-4 text-muted-foreground">{season(t.seasonId)?.name ?? "—"}</td>
                  <td className="p-4 text-muted-foreground">{formatLabel[t.format]}</td>
                  <td className="p-4 font-display text-lg font-bold">{t.teamIds.length}</td>
                  <td className="p-4 text-muted-foreground">
                    {fmtDate(t.startDate)} – {fmtDate(t.endDate)}
                  </td>
                  <td className="p-4">
                    <TournamentStatusBadge status={t.status} />
                  </td>
                  <td className="p-4">
                    <div className="flex justify-end gap-1">
                      <Button asChild size="sm" variant="ghost">
                        <Link to="/torneos/$tournamentId" params={{ tournamentId: t.id }}>
                          Ver
                        </Link>
                      </Button>
                      {manage && (
                        <>
                          <Button size="sm" variant="ghost" onClick={() => openEdit(t)}>
                            Editar
                          </Button>
                          <Button
                            size="sm"
                            variant="ghost"
                            className="text-destructive hover:text-destructive"
                            onClick={() => setDeleting(t)}
                          >
                            Eliminar
                          </Button>
                        </>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <TournamentFormDialog open={formOpen} onOpenChange={setFormOpen} tournament={editing} />
      <SeasonsDialog open={seasonsOpen} onOpenChange={setSeasonsOpen} />
      <DeleteTournamentDialog tournament={deleting} onOpenChange={(o) => !o && setDeleting(null)} />
    </div>
  );
}
