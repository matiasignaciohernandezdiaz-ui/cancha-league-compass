import { AlertTriangle } from "lucide-react";
import { toast } from "sonner";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { buttonVariants } from "@/components/ui/button";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import { teamAssociations } from "@/features/league/selectors";
import { useAuth } from "@/features/auth/auth-state";
import { historyStatuses } from "@/features/league/match-rules";
import type { TeamRecord } from "../types";

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

export function DeleteTeamDialog({
  team,
  onOpenChange,
  onDeleted,
}: {
  team: TeamRecord | null;
  onOpenChange: (o: boolean) => void;
  onDeleted?: () => void;
}) {
  const league = useLeague();
  const { deleteTeam } = useActions();
  const assoc = team ? teamAssociations(league, team.id) : null;
  const api = useAuth().mode === "api";
  const played =
    api &&
    league.matches.some(
      (m) => (m.homeId === team?.id || m.awayId === team?.id) && historyStatuses.includes(m.status),
    );
  const linked =
    !!assoc && (assoc.players > 0 || assoc.matches > 0 || assoc.tournaments.length > 0);
  const removed = assoc
    ? [
        assoc.players > 0 && plural(assoc.players, "jugador", "jugadores"),
        assoc.matches > 0 && plural(assoc.matches, "partido", "partidos"),
      ].filter(Boolean)
    : [];
  return (
    <AlertDialog open={!!team} onOpenChange={onOpenChange}>
      <AlertDialogContent className="border-border bg-card">
        <AlertDialogHeader>
          <AlertDialogTitle className="font-display text-2xl uppercase">
            ¿Eliminar {team?.name}?
          </AlertDialogTitle>
          <AlertDialogDescription>Esta acción no se puede deshacer.</AlertDialogDescription>
        </AlertDialogHeader>
        {linked && assoc && (
          <div className="flex gap-3 rounded-xl border border-warning/40 bg-warning/10 p-3 text-sm">
            <AlertTriangle className="h-5 w-5 shrink-0 text-warning" />
            <div>
              <p className="font-semibold text-warning">Este equipo tiene registros asociados</p>
              <p className="mt-1 text-muted-foreground">
                {played ? (
                  <>
                    Tiene partidos jugados: el servidor conserva su historial y no permite
                    eliminarlo. Cámbiale el estado a inactivo.
                  </>
                ) : (
                  <>
                    {api && <>Solo se elimina si no tiene historial deportivo. </>}
                    {removed.length > 0 && (
                      <>Al eliminarlo también se borrarán {removed.join(" y ")}. </>
                    )}
                    {assoc.tournaments.length > 0 && (
                      <>Se retirará de los torneos: {assoc.tournaments.join(", ")}.</>
                    )}
                  </>
                )}
              </p>
            </div>
          </div>
        )}
        <AlertDialogFooter>
          <AlertDialogCancel>Cancelar</AlertDialogCancel>
          <AlertDialogAction
            className={buttonVariants({ variant: "destructive" })}
            onClick={async () => {
              if (!team) return;
              const res = await deleteTeam(team.id);
              if (!res.ok) {
                toast.error("No se pudo eliminar", { description: res.error });
                return;
              }
              toast.success("Equipo eliminado", { description: team.name });
              onDeleted?.();
            }}
          >
            {linked && !api ? "Eliminar de todas formas" : "Eliminar equipo"}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
