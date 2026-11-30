import { toast } from "sonner";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import type { Tournament } from "@/features/league/types";

export function DeleteTournamentDialog({
  tournament,
  onOpenChange,
  onDeleted,
}: {
  tournament: Tournament | null;
  onOpenChange: (o: boolean) => void;
  onDeleted?: () => void;
}) {
  const { matches } = useLeague();
  const { deleteTournament } = useActions();
  const n = tournament ? matches.filter((m) => m.tournamentId === tournament.id).length : 0;
  const teams = tournament?.teamIds.length ?? 0;
  return (
    <ConfirmDialog
      open={!!tournament}
      onOpenChange={onOpenChange}
      title={`¿Eliminar ${tournament?.name ?? ""}?`}
      confirmLabel={n > 0 ? "Eliminar de todas formas" : "Eliminar torneo"}
      warning={
        n > 0 || teams > 0 ? (
          <>
            <p className="font-semibold text-warning">Este torneo tiene registros asociados</p>
            <p className="mt-1">
              {n > 0 && <>Se borrarán sus {n === 1 ? "1 partido" : `${n} partidos`}. </>}
              {teams > 0 && (
                <>
                  Se anularán {teams === 1 ? "1 inscripción" : `${teams} inscripciones`}; los
                  equipos no se eliminan.
                </>
              )}
            </p>
          </>
        ) : undefined
      }
      onConfirm={async () => {
        if (!tournament) return;
        const res = await deleteTournament(tournament.id);
        if (!res.ok) {
          toast.error("No se pudo eliminar", { description: res.error });
          return;
        }
        toast.success("Torneo eliminado", { description: tournament.name });
        onDeleted?.();
      }}
    />
  );
}
