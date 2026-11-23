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
import { associationsFor } from "../mock-data";
import { useTeams } from "../store";
import type { TeamRecord } from "../types";

export function DeleteTeamDialog({
  team,
  onOpenChange,
  onDeleted,
}: {
  team: TeamRecord | null;
  onOpenChange: (o: boolean) => void;
  onDeleted?: () => void;
}) {
  const { deleteTeam } = useTeams();
  const assoc = team ? associationsFor(team.id) : null;
  const linked = !!assoc && (assoc.matches > 0 || assoc.tournaments.length > 0);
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
                Participa en {assoc.matches} partido{assoc.matches === 1 ? "" : "s"} y en los
                torneos: {assoc.tournaments.join(", ")}. Al eliminarlo, esos registros quedarán sin
                este equipo.
              </p>
            </div>
          </div>
        )}
        <AlertDialogFooter>
          <AlertDialogCancel>Cancelar</AlertDialogCancel>
          <AlertDialogAction
            className={buttonVariants({ variant: "destructive" })}
            onClick={() => {
              if (!team) return;
              deleteTeam(team.id);
              toast.success("Equipo eliminado", { description: team.name });
              onDeleted?.();
            }}
          >
            {linked ? "Eliminar de todas formas" : "Eliminar equipo"}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
