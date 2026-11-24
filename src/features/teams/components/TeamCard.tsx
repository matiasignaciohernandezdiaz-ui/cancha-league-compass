import { Link } from "@tanstack/react-router";
import { CalendarDays, Eye, Pencil, Trash2, User, Users } from "lucide-react";
import { Button } from "@/components/ui/button";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import { rosterOf } from "@/features/league/selectors";
import type { TeamRecord } from "../types";
import { TeamStatusBadge } from "./TeamStatusBadge";

export const formatLongDate = (iso: string) =>
  new Date(iso + "T12:00:00").toLocaleDateString("es-CL", {
    day: "2-digit",
    month: "short",
    year: "numeric",
  });

export function TeamCard({
  team,
  onEdit,
  onDelete,
}: {
  team: TeamRecord;
  /** Si no se pasan, el botón no se muestra (permisos). */
  onEdit?: (() => void) | undefined;
  onDelete?: (() => void) | undefined;
}) {
  const { players } = useLeague();
  return (
    <article className="group relative overflow-hidden rounded-2xl border border-border bg-card p-5 shadow-card transition-all hover:-translate-y-0.5 hover:border-primary/30">
      <div className="absolute inset-x-0 top-0 h-1" style={{ background: team.color }} />
      <div className="flex items-start gap-4">
        <TeamCrest team={team} size="lg" />
        <div className="min-w-0 flex-1">
          <div className="flex items-start justify-between gap-2">
            <h3 className="truncate text-xl font-bold uppercase">{team.name}</h3>
            <TeamStatusBadge status={team.status} />
          </div>
          <p className="mt-0.5 flex items-center gap-1.5 truncate text-sm text-muted-foreground">
            <User className="h-3.5 w-3.5" />
            {team.coach || "Sin entrenador"}
          </p>
        </div>
      </div>
      <div className="mt-4 grid grid-cols-2 gap-2 text-xs">
        <div className="rounded-lg bg-surface/60 px-3 py-2">
          <p className="flex items-center gap-1 text-muted-foreground">
            <Users className="h-3 w-3" />
            Jugadores
          </p>
          <p className="font-display text-lg font-bold">{rosterOf(players, team.id).length}</p>
        </div>
        <div className="rounded-lg bg-surface/60 px-3 py-2">
          <p className="flex items-center gap-1 text-muted-foreground">
            <CalendarDays className="h-3 w-3" />
            Creado
          </p>
          <p className="mt-1 font-semibold">{formatLongDate(team.createdAt)}</p>
        </div>
      </div>
      <div className="mt-4 flex gap-2">
        <Button asChild size="sm" className="flex-1 font-semibold">
          <Link to="/equipos/$teamId" params={{ teamId: team.id }}>
            <Eye /> Ver perfil
          </Link>
        </Button>
        {onEdit && (
          <Button
            size="sm"
            variant="outline"
            className="border-border"
            onClick={onEdit}
            aria-label={`Editar ${team.name}`}
          >
            <Pencil />
          </Button>
        )}
        {onDelete && (
          <Button
            size="sm"
            variant="outline"
            className="border-border text-destructive hover:text-destructive"
            onClick={onDelete}
            aria-label={`Eliminar ${team.name}`}
          >
            <Trash2 />
          </Button>
        )}
      </div>
    </article>
  );
}
