import { toast } from "sonner";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { useLeague } from "@/features/league/store";
import type { Player } from "@/features/league/types";

const plural = (n: number, one: string, many: string) => `${n} ${n === 1 ? one : many}`;

export function DeletePlayerDialog({
  player,
  onOpenChange,
  onDeleted,
}: {
  player: Player | null;
  onOpenChange: (o: boolean) => void;
  onDeleted?: () => void;
}) {
  const { deletePlayer } = useLeague();
  const s = player?.stats;
  const hasStats = !!s && s.matches + s.goals + s.assists + s.yellow + s.red > 0;
  return (
    <ConfirmDialog
      open={!!player}
      onOpenChange={onOpenChange}
      title={`¿Eliminar a ${player?.firstName ?? ""} ${player?.lastName ?? ""}?`}
      confirmLabel="Eliminar jugador"
      warning={
        hasStats && s ? (
          <>
            <p className="font-semibold text-warning">
              Este jugador tiene estadísticas registradas
            </p>
            <p className="mt-1">
              {plural(s.matches, "partido", "partidos")}, {plural(s.goals, "gol", "goles")} y{" "}
              {plural(s.assists, "asistencia", "asistencias")} dejarán de contarse en goleadores y
              estadísticas.
            </p>
          </>
        ) : undefined
      }
      onConfirm={() => {
        if (!player) return;
        deletePlayer(player.id);
        toast.success("Jugador eliminado", {
          description: `${player.firstName} ${player.lastName}`,
        });
        onDeleted?.();
      }}
    />
  );
}
