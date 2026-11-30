import { toast } from "sonner";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import { useAuth } from "@/features/auth/auth-state";
import { historyStatuses } from "@/features/league/match-rules";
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
  const api = useAuth().mode === "api";
  const archived = api && tournament?.status === "archivado";
  const played =
    api &&
    matches.some((m) => m.tournamentId === tournament?.id && historyStatuses.includes(m.status));
  const teams = tournament?.teamIds.length ?? 0;
  return (
    <ConfirmDialog
      open={!!tournament}
      onOpenChange={onOpenChange}
      title={`¿Eliminar ${tournament?.name ?? ""}?`}
      confirmLabel={!api && n > 0 ? "Eliminar de todas formas" : "Eliminar torneo"}
      warning={
        archived ? (
          <p>El torneo está archivado: el servidor no permite eliminarlo.</p>
        ) : played ? (
          <p>
            Tiene partidos jugados: el servidor conserva su historial y no permite eliminarlo.
            Finalízalo y archívalo.
          </p>
        ) : n > 0 || teams > 0 ? (
          <>
            <p className="font-semibold text-warning">Este torneo tiene registros asociados</p>
            <p className="mt-1">
              {api && <>Solo se elimina si no tiene historial deportivo. En ese caso: </>}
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
