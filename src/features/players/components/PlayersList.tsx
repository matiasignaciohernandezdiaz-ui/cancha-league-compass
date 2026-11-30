import { useMemo, useState } from "react";
import { LayoutGrid, List, Plus, Search, UserX } from "lucide-react";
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
import { useLeague } from "@/features/league/store";
import { filterPlayers, statsOf, type PlayerFilter } from "@/features/league/selectors";
import { ALL_SCOPE, isBusy, useStatsData } from "@/features/league/server-data";
import { ServerNotice } from "@/components/common/ServerNotice";
import { options, playerStatus } from "@/features/league/labels";
import { positionLabel, type Player, type Position } from "@/features/league/types";
import { PlayerCard } from "./PlayerCard";
import { PlayerFormDialog } from "./PlayerFormDialog";
import { DeletePlayerDialog } from "./DeletePlayerDialog";
import { useCan } from "@/features/auth/useCan";
import { PlayerAvatar, PlayerStatusBadge } from "./PlayerBits";
import { ageLabel } from "../age";

const noFilter: PlayerFilter = { q: "", teamId: "todos", position: "todas", status: "todos" };

export function PlayersList() {
  const { players, teams, getTeam } = useLeague();
  const statsData = useStatsData(ALL_SCOPE);
  const canDo = useCan();
  const creatableTeams = teams.filter((t) => canDo("player.create", { teamId: t.id }));
  const canEdit = (p: Player) => canDo("player.edit", { teamId: p.teamId });
  const canDelete = (p: Player) => canDo("player.delete", { teamId: p.teamId });
  const showAge = (p: Player) => canDo("personal.view", { teamId: p.teamId });
  const [filter, setFilter] = useState<PlayerFilter>(noFilter);
  const [view, setView] = useState<"grid" | "table">("grid");
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<Player | undefined>();
  const [deleting, setDeleting] = useState<Player | null>(null);

  const filtered = useMemo(() => filterPlayers(players, filter), [players, filter]);
  const set = <K extends keyof PlayerFilter>(k: K, v: PlayerFilter[K]) =>
    setFilter((f) => ({ ...f, [k]: v }));

  const openCreate = () => {
    setEditing(undefined);
    setFormOpen(true);
  };
  const openEdit = (p: Player) => {
    setEditing(p);
    setFormOpen(true);
  };

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Liga"
        title="Jugadores"
        description={`${players.length} jugadores registrados en ${teams.length} equipos.`}
        actions={
          creatableTeams.length > 0 && (
            <Button onClick={openCreate} className="rounded-xl font-bold shadow-glow">
              <Plus /> Registrar jugador
            </Button>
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
            aria-label="Buscar jugador por nombre"
          />
        </div>
        <div className="flex gap-2">
          <div className="grid flex-1 grid-cols-1 gap-2 sm:grid-cols-3 xl:flex xl:flex-none">
            <Select value={filter.teamId} onValueChange={(v) => set("teamId", v)}>
              <SelectTrigger className="w-full xl:w-44" aria-label="Filtrar por equipo">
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
            <Select
              value={filter.position}
              onValueChange={(v) => set("position", v as PlayerFilter["position"])}
            >
              <SelectTrigger className="w-full xl:w-40" aria-label="Filtrar por posición">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="todas">Todas las posiciones</SelectItem>
                {(Object.keys(positionLabel) as Position[]).map((p) => (
                  <SelectItem key={p} value={p}>
                    {positionLabel[p]}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            <Select
              value={filter.status}
              onValueChange={(v) => set("status", v as PlayerFilter["status"])}
            >
              <SelectTrigger className="w-full xl:w-40" aria-label="Filtrar por estado">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="todos">Todos los estados</SelectItem>
                {options(playerStatus).map((o) => (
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

      {statsData.error && <ServerNotice state={statsData} />}
      {filtered.length === 0 ? (
        <div className="pitch-lines flex flex-col items-center rounded-2xl border border-dashed border-border bg-card py-16 text-center">
          <UserX className="h-12 w-12 text-muted-foreground" />
          <h2 className="mt-4 text-2xl font-bold uppercase">
            {players.length ? "Sin resultados" : "Aún no hay jugadores"}
          </h2>
          <p className="mt-1 text-sm text-muted-foreground">
            {players.length
              ? "Prueba con otra búsqueda o filtros."
              : teams.length
                ? "Registra el primer jugador de tu liga."
                : "Primero registra un equipo."}
          </p>
          {players.length ? (
            <Button variant="outline" className="mt-5" onClick={() => setFilter(noFilter)}>
              Limpiar filtros
            </Button>
          ) : creatableTeams.length ? (
            <Button className="mt-5 font-bold" onClick={openCreate}>
              <Plus /> Registrar jugador
            </Button>
          ) : (
            <Button asChild className="mt-5 font-bold">
              <Link to="/equipos">Ir a equipos</Link>
            </Button>
          )}
        </div>
      ) : view === "grid" ? (
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {filtered.map((p) => (
            <PlayerCard
              key={p.id}
              player={p}
              team={getTeam(p.teamId)}
              goals={isBusy(statsData) ? undefined : statsOf(statsData.players, p.id).goals}
              showAge={showAge(p)}
              onEdit={canEdit(p) ? () => openEdit(p) : undefined}
              onDelete={canDelete(p) ? () => setDeleting(p) : undefined}
            />
          ))}
        </div>
      ) : (
        <div className="overflow-x-auto rounded-2xl border border-border bg-card">
          <table className="w-full text-sm">
            <thead className="text-left text-xs uppercase tracking-wider text-muted-foreground">
              <tr className="border-b border-border">
                <th className="p-4">Jugador</th>
                <th className="p-4">Equipo</th>
                <th className="p-4">Posición</th>
                <th className="p-4">Dorsal</th>
                <th className="p-4">Edad</th>
                <th className="p-4">Nacionalidad</th>
                <th className="p-4">Estado</th>
                <th className="p-4 text-right">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {filtered.map((p) => {
                const team = getTeam(p.teamId);
                return (
                  <tr
                    key={p.id}
                    className="border-b border-border last:border-0 hover:bg-surface/40"
                  >
                    <td className="p-4">
                      <div className="flex items-center gap-3">
                        <PlayerAvatar player={p} team={team} size="sm" />
                        <span className="font-semibold">
                          {p.firstName} {p.lastName}
                        </span>
                      </div>
                    </td>
                    <td className="p-4 text-muted-foreground">{team?.name ?? "—"}</td>
                    <td className="p-4 text-muted-foreground">{positionLabel[p.position]}</td>
                    <td className="p-4 font-display text-lg font-bold">{p.number}</td>
                    <td className="p-4 text-muted-foreground">
                      {showAge(p) ? ageLabel(p.birthDate) : "—"}
                    </td>
                    <td className="p-4 text-muted-foreground">{p.nationality || "—"}</td>
                    <td className="p-4">
                      <PlayerStatusBadge status={p.status} />
                    </td>
                    <td className="p-4">
                      <div className="flex justify-end gap-1">
                        <Button asChild size="sm" variant="ghost">
                          <Link to="/jugadores/$playerId" params={{ playerId: p.id }}>
                            Ver
                          </Link>
                        </Button>
                        {canEdit(p) && (
                          <Button size="sm" variant="ghost" onClick={() => openEdit(p)}>
                            Editar
                          </Button>
                        )}
                        {canDelete(p) && (
                          <Button
                            size="sm"
                            variant="ghost"
                            className="text-destructive hover:text-destructive"
                            onClick={() => setDeleting(p)}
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

      <PlayerFormDialog
        open={formOpen}
        onOpenChange={setFormOpen}
        player={editing}
        defaultTeamId={filter.teamId === "todos" ? creatableTeams[0]?.id : filter.teamId}
      />
      <DeletePlayerDialog player={deleting} onOpenChange={(o) => !o && setDeleting(null)} />
    </div>
  );
}
