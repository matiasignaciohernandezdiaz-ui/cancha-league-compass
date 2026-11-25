import { useMemo, useState } from "react";
import { LayoutGrid, List, Plus, Search, ShieldOff } from "lucide-react";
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
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import { rosterOf } from "@/features/league/selectors";
import type { TeamRecord, TeamStatus } from "../types";
import { TeamCard, formatLongDate } from "./TeamCard";
import { TeamFormDialog } from "./TeamFormDialog";
import { DeleteTeamDialog } from "./DeleteTeamDialog";
import { useCan } from "@/features/auth/useCan";
import { TeamStatusBadge, teamStatusOptions } from "./TeamStatusBadge";

export function TeamsList() {
  const { teams, players } = useLeague();
  const canDo = useCan();
  const canEdit = (t: TeamRecord) => canDo("team.edit", { teamId: t.id });
  const canDelete = (t: TeamRecord) => canDo("team.delete", { teamId: t.id });
  const [q, setQ] = useState("");
  const [status, setStatus] = useState<TeamStatus | "todos">("todos");
  const [view, setView] = useState<"grid" | "table">("grid");
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<TeamRecord | undefined>();
  const [deleting, setDeleting] = useState<TeamRecord | null>(null);

  const filtered = useMemo(
    () =>
      teams.filter(
        (t) =>
          (status === "todos" || t.status === status) &&
          (t.name + " " + t.coach).toLowerCase().includes(q.trim().toLowerCase()),
      ),
    [teams, q, status],
  );

  const openCreate = () => {
    setEditing(undefined);
    setFormOpen(true);
  };
  const openEdit = (t: TeamRecord) => {
    setEditing(t);
    setFormOpen(true);
  };

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Liga"
        title="Equipos"
        description={`${teams.length} equipos registrados en la liga.`}
        actions={
          canDo("team.create") && (
            <Button onClick={openCreate} className="rounded-xl font-bold shadow-glow">
              <Plus /> Registrar equipo
            </Button>
          )
        }
      />

      <div className="mb-5 flex flex-col gap-3 rounded-2xl border border-border bg-card p-3 sm:flex-row sm:items-center">
        <div className="relative flex-1">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={q}
            onChange={(e) => setQ(e.target.value)}
            placeholder="Buscar por equipo o entrenador…"
            aria-label="Buscar equipo por nombre o entrenador"
            className="pl-9"
          />
        </div>
        <div className="flex gap-2">
          <Select value={status} onValueChange={(v) => setStatus(v as TeamStatus | "todos")}>
            <SelectTrigger className="w-full sm:w-40">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="todos">Todos los estados</SelectItem>
              {teamStatusOptions.map((o) => (
                <SelectItem key={o.value} value={o.value}>
                  {o.label}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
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
          <ShieldOff className="h-12 w-12 text-muted-foreground" />
          <h2 className="mt-4 text-2xl font-bold uppercase">
            {teams.length ? "Sin resultados" : "Aún no hay equipos"}
          </h2>
          <p className="mt-1 text-sm text-muted-foreground">
            {teams.length
              ? "Prueba con otra búsqueda o estado."
              : "Registra el primer equipo de tu liga."}
          </p>
          {teams.length ? (
            <Button
              variant="outline"
              className="mt-5"
              onClick={() => {
                setQ("");
                setStatus("todos");
              }}
            >
              Limpiar filtros
            </Button>
          ) : (
            canDo("team.create") && (
              <Button className="mt-5 font-bold" onClick={openCreate}>
                <Plus /> Registrar equipo
              </Button>
            )
          )}
        </div>
      ) : view === "grid" ? (
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
          {filtered.map((t) => (
            <TeamCard
              key={t.id}
              team={t}
              onEdit={canEdit(t) ? () => openEdit(t) : undefined}
              onDelete={canDelete(t) ? () => setDeleting(t) : undefined}
            />
          ))}
        </div>
      ) : (
        <div className="overflow-x-auto rounded-2xl border border-border bg-card">
          <table className="w-full text-sm">
            <thead className="text-left text-xs uppercase tracking-wider text-muted-foreground">
              <tr className="border-b border-border">
                <th className="p-4">Equipo</th>
                <th className="p-4">Entrenador</th>
                <th className="p-4">Jugadores</th>
                <th className="p-4">Creado</th>
                <th className="p-4">Estado</th>
                <th className="p-4 text-right">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {filtered.map((t) => (
                <tr key={t.id} className="border-b border-border last:border-0 hover:bg-surface/40">
                  <td className="p-4">
                    <div className="flex items-center gap-3">
                      <TeamCrest team={t} size="sm" />
                      <span className="font-semibold">{t.name}</span>
                    </div>
                  </td>
                  <td className="p-4 text-muted-foreground">{t.coach || "—"}</td>
                  <td className="p-4 font-display text-lg font-bold">
                    {rosterOf(players, t.id).length}
                  </td>
                  <td className="p-4 text-muted-foreground">{formatLongDate(t.createdAt)}</td>
                  <td className="p-4">
                    <TeamStatusBadge status={t.status} />
                  </td>
                  <td className="p-4">
                    <div className="flex justify-end gap-1">
                      <Button asChild size="sm" variant="ghost">
                        <Link to="/equipos/$teamId" params={{ teamId: t.id }}>
                          Ver
                        </Link>
                      </Button>
                      {canEdit(t) && (
                        <Button size="sm" variant="ghost" onClick={() => openEdit(t)}>
                          Editar
                        </Button>
                      )}
                      {canDelete(t) && (
                        <Button
                          size="sm"
                          variant="ghost"
                          className="text-destructive hover:text-destructive"
                          onClick={() => setDeleting(t)}
                        >
                          Eliminar
                        </Button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <TeamFormDialog open={formOpen} onOpenChange={setFormOpen} team={editing} />
      <DeleteTeamDialog team={deleting} onOpenChange={(o) => !o && setDeleting(null)} />
    </div>
  );
}
