import { TeamCrest } from "@/components/common/TeamCrest";
import { Pill } from "@/components/common/Pill";
import { playerStatus } from "@/features/league/labels";
import type { Player, PlayerStatus, TeamRecord } from "@/features/league/types";

// Piezas visuales del módulo Jugadores, construidas con los componentes existentes.

const initials = (p: Pick<Player, "firstName" | "lastName">) =>
  ((p.firstName[0] ?? "") + (p.lastName[0] ?? "")).toUpperCase() || "J";

/** Foto del jugador o, si no tiene, sus iniciales con el color del equipo (mismo estilo que el escudo). */
export function PlayerAvatar({
  player,
  team,
  size = "md",
}: {
  player: Pick<Player, "firstName" | "lastName" | "photoUrl">;
  team?: Pick<TeamRecord, "color"> | undefined;
  size?: "sm" | "md" | "lg" | "xl";
}) {
  return (
    <TeamCrest
      size={size}
      team={{
        short: initials(player),
        color: team?.color ?? "var(--secondary)",
        crestUrl: player.photoUrl,
        name: `${player.firstName} ${player.lastName}`,
      }}
    />
  );
}

export function PlayerStatusBadge({ status }: { status: PlayerStatus }) {
  const s = playerStatus[status];
  return <Pill tone={s.tone}>{s.label}</Pill>;
}
