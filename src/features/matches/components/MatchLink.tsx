import { Link } from "@tanstack/react-router";
import { MatchRow } from "@/components/dashboard/MatchRow";
import type { Match } from "@/features/league/types";

/** MatchRow existente con enlace a la ficha del partido y una línea de contexto opcional. */
export function MatchLink({ match, caption }: { match: Match; caption?: string | undefined }) {
  return (
    <Link to="/partidos/$matchId" params={{ matchId: match.id }} className="block">
      {caption && <p className="mb-1.5 truncate px-1 text-xs text-muted-foreground">{caption}</p>}
      <MatchRow match={match} />
    </Link>
  );
}
