import { useLeague } from "@/features/league/store";

// Acceso del módulo Equipos al estado único de la liga (LeagueProvider).
export function useTeams() {
  const { teams, getTeam, createTeam, updateTeam, deleteTeam } = useLeague();
  return { teams, getTeam, createTeam, updateTeam, deleteTeam };
}
