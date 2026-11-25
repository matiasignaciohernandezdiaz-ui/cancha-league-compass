import { useMemo } from "react";
import { useLeague } from "@/features/league/store";
import {
  can,
  visibleTournament,
  type Action,
  type PermissionContext,
} from "@/features/league/permissions";
import type { Match, Tournament } from "@/features/league/types";

/**
 * Permisos del usuario de la sesión para ocultar acciones en la interfaz.
 * Solo experiencia de uso: el store vuelve a comprobarlos y el backend será la autoridad real.
 */
export function useCan() {
  const { actor } = useLeague();
  return (action: Action, ctx?: PermissionContext) => can(actor, action, ctx);
}

/** Torneos que el usuario puede ver (los borradores no son públicos). */
export function useVisibleTournaments(): Tournament[] {
  const { actor, tournaments } = useLeague();
  return useMemo(
    () => tournaments.filter((t) => visibleTournament(actor, t)),
    [actor, tournaments],
  );
}

/** Partidos de torneos visibles: base para paneles, perfiles y estadísticas públicas. */
export function useVisibleMatches(): Match[] {
  const { matches } = useLeague();
  const visible = useVisibleTournaments();
  return useMemo(() => {
    const ids = new Set(visible.map((t) => t.id));
    return matches.filter((m) => ids.has(m.tournamentId));
  }, [matches, visible]);
}
