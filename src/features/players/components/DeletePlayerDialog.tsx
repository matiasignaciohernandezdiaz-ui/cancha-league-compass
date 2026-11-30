import { toast } from "sonner";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import { playerHasHistory, statsByPlayer, statsOf } from "@/features/league/selectors";
import { useAuth } from "@/features/auth/auth-state";
import type { Player } from "@/features/league/types";

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

/** Un jugador con historial no se elimina (equivale a una FK en SQL): se sugiere cambiar su estado. */
export function DeletePlayerDialog({
  player,
  onOpenChange,
  onDeleted,
}: {
  player: Player | null;
  onOpenChange: (o: boolean) => void;
  onDeleted?: () => void;
}) {
  const { matches, events } = useLeague();
  const { deletePlayer } = useActions();
  const known = useAuth().mode === "demo";
  const blocked = !!player && playerHasHistory(matches, events, player.id);
  const s = player ? statsOf(statsByPlayer(matches, events), player.id) : undefined;
  return (
    <ConfirmDialog
      open={!!player}
      onOpenChange={onOpenChange}
      title={`¿Eliminar a ${player?.firstName ?? ""} ${player?.lastName ?? ""}?`}
      confirmLabel="Eliminar jugador"
      warning={
        blocked && s ? (
          <>
            <p className="font-semibold text-warning">Este jugador tiene historial</p>
            <p className="mt-1">
              {known && (
                <>
                  {plural(s.matches, "partido jugado", "partidos jugados")},{" "}
                  {plural(s.goals, "gol", "goles")} y{" "}
                  {plural(s.yellow + s.red, "tarjeta", "tarjetas")}.{" "}
                </>
              )}
              No se puede eliminar sin alterar resultados: cámbiale el estado.
            </p>
          </>
        ) : undefined
      }
      onConfirm={async () => {
        if (!player) return;
        const res = await deletePlayer(player.id);
        if (!res.ok) {
          toast.error("No se pudo eliminar", { description: res.error });
          return;
        }
        toast.success("Jugador eliminado", {
          description: `${player.firstName} ${player.lastName}`,
        });
        onDeleted?.();
      }}
    />
  );
}
