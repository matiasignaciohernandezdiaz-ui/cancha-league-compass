import { toast } from "sonner";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import { useAuth } from "@/features/auth/auth-state";
import { startedStatuses } from "@/features/league/match-rules";
import type { Match } from "@/features/league/types";

export function DeleteMatchDialog({
  match,
  onOpenChange,
  onDeleted,
}: {
  match: Match | null;
  onOpenChange: (o: boolean) => void;
  onDeleted?: () => void;
}) {
  const { events, getTeam } = useLeague();
  const { deleteMatch } = useActions();
  const api = useAuth().mode === "api";
  const blocked = api && !!match && startedStatuses.includes(match.status);
  const n = match ? events.filter((e) => e.matchId === match.id).length : 0;
  const finished = match?.status === "finalizado";
  const title = match
    ? `¿Eliminar ${getTeam(match.homeId)?.short ?? "—"} vs ${getTeam(match.awayId)?.short ?? "—"}?`
    : "";
  return (
    <ConfirmDialog
      open={!!match}
      onOpenChange={onOpenChange}
      title={title}
      confirmLabel={!api && finished ? "Eliminar de todas formas" : "Eliminar partido"}
      warning={
        blocked ? (
          <p>El partido ya se inició: el servidor conserva su historial y no permite eliminarlo.</p>
        ) : !api && (finished || n > 0) ? (
          <>
            <p className="font-semibold text-warning">Este partido tiene registros</p>
            <p className="mt-1">
              {n > 0 && <>Se borrarán sus {n === 1 ? "1 evento" : `${n} eventos`}. </>}
              {finished && (
                <>Su resultado dejará de contar en la clasificación y en las estadísticas.</>
              )}
            </p>
          </>
        ) : undefined
      }
      onConfirm={async () => {
        if (!match) return;
        const res = await deleteMatch(match.id);
        if (!res.ok) {
          toast.error("No se pudo eliminar", { description: res.error });
          return;
        }
        toast.success("Partido eliminado", { description: title.replace(/^¿Eliminar |\?$/g, "") });
        onDeleted?.();
      }}
    />
  );
}
