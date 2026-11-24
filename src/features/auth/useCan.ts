import { useLeague } from "@/features/league/store";
import {
  can,
  visibleTournament,
  type Action,
  type PermissionContext,
} from "@/features/league/permissions";
import type { Tournament } from "@/features/league/types";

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
  return tournaments.filter((t) => visibleTournament(actor, t));
}
