import { useState } from "react";
import { Link } from "@tanstack/react-router";
import { Trash2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Pill } from "@/components/common/Pill";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { useLeague } from "@/features/league/store";
import { fmtDate } from "@/features/league/labels";
import {
  formatCLP,
  sanctionProgress,
  type SanctionRecord,
} from "@/features/league/discipline-rules";
import type { Fine } from "@/features/league/types";

const row = "flex flex-wrap items-center gap-x-3 gap-y-2 rounded-xl bg-surface/50 p-3";

/** Sanciones automáticas y manuales con su avance (informativo). */
export function SanctionList({ records, empty }: { records: SanctionRecord[]; empty: string }) {
  const { players, matches, tournaments, deleteSanction } = useLeague();
  const [deleting, setDeleting] = useState<SanctionRecord | null>(null);
  if (records.length === 0)
    return <p className="py-6 text-center text-sm text-muted-foreground">{empty}</p>;
  return (
    <div className="space-y-2">
      {records.map((s) => {
        const p = players.find((x) => x.id === s.playerId);
        const pr = sanctionProgress(s, matches, players);
        return (
          <div key={s.id} className={row}>
            <div className="min-w-0 flex-1">
              {p ? (
                <Link
                  to="/jugadores/$playerId"
                  params={{ playerId: p.id }}
                  className="text-sm font-semibold hover:underline"
                >
                  {p.firstName} {p.lastName}
                </Link>
              ) : (
                <span className="text-sm font-semibold">Jugador eliminado</span>
              )}
              <p className="truncate text-xs text-muted-foreground">
                {s.reason} · {tournaments.find((t) => t.id === s.tournamentId)?.name ?? "—"} ·{" "}
                {fmtDate(s.date)} · {s.matches === 1 ? "1 partido" : `${s.matches} partidos`}
              </p>
            </div>
            <Pill tone={s.kind === "manual" ? "secondary" : "muted"} dot={false}>
              {s.kind === "manual" ? "Manual" : "Automática"}
            </Pill>
            <Pill tone={pr.completed ? "primary" : "warning"}>
              {pr.completed ? "Cumplida" : `Faltan ${pr.remaining}`}
            </Pill>
            {s.kind === "manual" && (
              <Button
                size="icon"
                variant="ghost"
                className="h-8 w-8 text-destructive hover:text-destructive"
                onClick={() => setDeleting(s)}
                aria-label="Eliminar sanción"
              >
                <Trash2 />
              </Button>
            )}
          </div>
        );
      })}
      <ConfirmDialog
        open={!!deleting}
        onOpenChange={(o) => !o && setDeleting(null)}
        title="¿Eliminar sanción?"
        confirmLabel="Eliminar sanción"
        onConfirm={() => {
          if (!deleting) return;
          deleteSanction(deleting.id);
          toast.success("Sanción eliminada", { description: deleting.reason });
        }}
      />
    </div>
  );
}

/** Multas con su estado (pendiente/pagada). */
export function FineList({ fines, empty }: { fines: Fine[]; empty: string }) {
  const { players, getTeam, setFineStatus, deleteFine } = useLeague();
  const [deleting, setDeleting] = useState<Fine | null>(null);
  if (fines.length === 0)
    return <p className="py-6 text-center text-sm text-muted-foreground">{empty}</p>;
  return (
    <div className="space-y-2">
      {fines.map((f) => {
        const p = f.playerId ? players.find((x) => x.id === f.playerId) : undefined;
        const team = f.teamId ? getTeam(f.teamId) : undefined;
        const who = p ? `${p.firstName} ${p.lastName}` : (team?.name ?? "—");
        const paid = f.status === "pagada";
        return (
          <div key={f.id} className={row}>
            <div className="min-w-0 flex-1">
              <p className="text-sm font-semibold">{who}</p>
              <p className="truncate text-xs text-muted-foreground">
                {p ? "Jugador" : "Equipo"} · {f.reason} · {fmtDate(f.date)}
              </p>
            </div>
            <span className="font-display text-lg font-extrabold">{formatCLP(f.amount)}</span>
            <Pill tone={paid ? "primary" : "warning"}>{paid ? "Pagada" : "Pendiente"}</Pill>
            <Button
              size="sm"
              variant="outline"
              className="border-border"
              onClick={() => {
                setFineStatus(f.id, paid ? "pendiente" : "pagada");
                toast.success(paid ? "Multa marcada como pendiente" : "Multa marcada como pagada");
              }}
            >
              {paid ? "Marcar pendiente" : "Marcar pagada"}
            </Button>
            <Button
              size="icon"
              variant="ghost"
              className="h-8 w-8 text-destructive hover:text-destructive"
              onClick={() => setDeleting(f)}
              aria-label="Eliminar multa"
            >
              <Trash2 />
            </Button>
          </div>
        );
      })}
      <ConfirmDialog
        open={!!deleting}
        onOpenChange={(o) => !o && setDeleting(null)}
        title="¿Eliminar multa?"
        confirmLabel="Eliminar multa"
        onConfirm={() => {
          if (!deleting) return;
          deleteFine(deleting.id);
          toast.success("Multa eliminada", { description: formatCLP(deleting.amount) });
        }}
      />
    </div>
  );
}
