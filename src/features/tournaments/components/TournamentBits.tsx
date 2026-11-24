import { Pill } from "@/components/common/Pill";
import { TeamCrest } from "@/components/common/TeamCrest";
import { tournamentStatus } from "@/features/league/labels";
import type { Tournament, TournamentFormat, TournamentStatus } from "@/features/league/types";

// Piezas visuales del módulo Torneos, construidas con los componentes existentes.

const formatColor: Record<TournamentFormat, string> = {
  liga: "var(--primary)",
  eliminacion: "var(--secondary)",
  grupos: "#3BA7F5", // azul de la paleta de equipos
};

const initials = (name: string) =>
  name
    .split(/\s+/)
    .filter((w) => /^[\p{L}\d]/u.test(w))
    .map((w) => w[0])
    .join("")
    .slice(0, 3)
    .toUpperCase() || "T";

/** Distintivo del torneo con el mismo estilo que el escudo de los equipos. */
export function TournamentBadge({
  tournament,
  size = "md",
}: {
  tournament: Pick<Tournament, "name" | "format">;
  size?: "sm" | "md" | "lg" | "xl";
}) {
  return (
    <TeamCrest
      size={size}
      team={{
        short: initials(tournament.name),
        color: formatColor[tournament.format],
        name: tournament.name,
      }}
    />
  );
}

export function TournamentStatusBadge({ status }: { status: TournamentStatus }) {
  const s = tournamentStatus[status];
  return <Pill tone={s.tone}>{s.label}</Pill>;
}
