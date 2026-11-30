import { Link } from "@tanstack/react-router";
import { Cake, Eye, Goal, Hash, Pencil, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { positionLabel, type Player, type TeamRecord } from "@/features/league/types";
import { PlayerAvatar, PlayerStatusBadge } from "./PlayerBits";
import { ageLabel } from "../age";

// Misma composición que TeamCard para mantener el lenguaje visual.
export function PlayerCard({
  player,
  team,
  goals,
  showAge = true,
  onEdit,
  onDelete,
}: {
  player: Player;
  team: TeamRecord | undefined;
  /** Sin valor mientras no se conoce. */
  goals: number | undefined;
  /** La edad es un dato personal: se oculta según permisos. */
  showAge?: boolean;
  /** Si no se pasan, el botón no se muestra (permisos). */
  onEdit?: (() => void) | undefined;
  onDelete?: (() => void) | undefined;
}) {
  const name = `${player.firstName} ${player.lastName}`;
  return (
    <article className="group relative overflow-hidden rounded-2xl border border-border bg-card p-5 shadow-card transition-all hover:-translate-y-0.5 hover:border-primary/30">
      <div
        className="absolute inset-x-0 top-0 h-1"
        style={{ background: team?.color ?? "var(--border)" }}
      />
      <div className="flex items-start gap-4">
        <PlayerAvatar player={player} team={team} size="lg" />
        <div className="min-w-0 flex-1">
          <div className="flex items-start justify-between gap-2">
            <h3 className="truncate text-xl font-bold uppercase">{name}</h3>
            <PlayerStatusBadge status={player.status} />
          </div>
          <p className="mt-0.5 truncate text-sm text-muted-foreground">
            {team?.name ?? "Sin equipo"} · {positionLabel[player.position]}
          </p>
        </div>
      </div>
      <div className="mt-4 grid grid-cols-3 gap-2 text-xs">
        <div className="rounded-lg bg-surface/60 px-3 py-2">
          <p className="flex items-center gap-1 text-muted-foreground">
            <Hash className="h-3 w-3" />
            Dorsal
          </p>
          <p className="font-display text-lg font-bold">{player.number}</p>
        </div>
        <div className="rounded-lg bg-surface/60 px-3 py-2">
          <p className="flex items-center gap-1 text-muted-foreground">
            <Goal className="h-3 w-3" />
            Goles
          </p>
          <p className="font-display text-lg font-bold">{goals ?? "—"}</p>
        </div>
        <div className="rounded-lg bg-surface/60 px-3 py-2">
          <p className="flex items-center gap-1 text-muted-foreground">
            <Cake className="h-3 w-3" />
            Edad
          </p>
          <p className="mt-1 font-semibold">{showAge ? ageLabel(player.birthDate) : "—"}</p>
        </div>
      </div>
      <div className="mt-4 flex gap-2">
        <Button asChild size="sm" className="flex-1 font-semibold">
          <Link to="/jugadores/$playerId" params={{ playerId: player.id }}>
            <Eye /> Ver perfil
          </Link>
        </Button>
        {onEdit && (
          <Button
            size="sm"
            variant="outline"
            className="border-border"
            onClick={onEdit}
            aria-label={`Editar ${name}`}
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
            aria-label={`Eliminar ${name}`}
          >
            <Trash2 />
          </Button>
        )}
      </div>
    </article>
  );
}
