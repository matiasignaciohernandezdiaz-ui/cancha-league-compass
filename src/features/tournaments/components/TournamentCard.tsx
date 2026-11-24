import { Link } from "@tanstack/react-router";
import { CalendarDays, Eye, Pencil, Shield, Swords, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { fmtDate, formatLabel } from "@/features/league/labels";
import type { Tournament } from "@/features/league/types";
import { TournamentBadge, TournamentStatusBadge } from "./TournamentBits";

// Misma composición que TeamCard para mantener el lenguaje visual.
export function TournamentCard({
  tournament: t,
  seasonName,
  played,
  total,
  onEdit,
  onDelete,
}: {
  tournament: Tournament;
  seasonName: string;
  played: number;
  total: number;
  /** Si no se pasan, el botón no se muestra (permisos). */
  onEdit?: (() => void) | undefined;
  onDelete?: (() => void) | undefined;
}) {
  return (
    <article className="group relative overflow-hidden rounded-2xl border border-border bg-card p-5 shadow-card transition-all hover:-translate-y-0.5 hover:border-primary/30">
      <div className="flex items-start gap-4">
        <TournamentBadge tournament={t} size="lg" />
        <div className="min-w-0 flex-1">
          <div className="flex items-start justify-between gap-2">
            <h3 className="truncate text-xl font-bold uppercase">{t.name}</h3>
            <TournamentStatusBadge status={t.status} />
          </div>
          <p className="mt-0.5 truncate text-sm text-muted-foreground">
            {formatLabel[t.format]} · {seasonName}
          </p>
        </div>
      </div>
      <div className="mt-4 grid grid-cols-3 gap-2 text-xs">
        <div className="rounded-lg bg-surface/60 px-3 py-2">
          <p className="flex items-center gap-1 text-muted-foreground">
            <Shield className="h-3 w-3" />
            Equipos
          </p>
          <p className="font-display text-lg font-bold">{t.teamIds.length}</p>
        </div>
        <div className="rounded-lg bg-surface/60 px-3 py-2">
          <p className="flex items-center gap-1 text-muted-foreground">
            <Swords className="h-3 w-3" />
            Jugados
          </p>
          <p className="font-display text-lg font-bold">
            {played}
            <span className="text-sm text-muted-foreground">/{total}</span>
          </p>
        </div>
        <div className="rounded-lg bg-surface/60 px-3 py-2">
          <p className="flex items-center gap-1 text-muted-foreground">
            <CalendarDays className="h-3 w-3" />
            Inicio
          </p>
          <p className="mt-1 font-semibold">{fmtDate(t.startDate)}</p>
        </div>
      </div>
      <div className="mt-4 flex gap-2">
        <Button asChild size="sm" className="flex-1 font-semibold">
          <Link to="/torneos/$tournamentId" params={{ tournamentId: t.id }}>
            <Eye /> Ver torneo
          </Link>
        </Button>
        {onEdit && (
          <Button
            size="sm"
            variant="outline"
            className="border-border"
            onClick={onEdit}
            aria-label={`Editar ${t.name}`}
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
            aria-label={`Eliminar ${t.name}`}
          >
            <Trash2 />
          </Button>
        )}
      </div>
    </article>
  );
}
