import { useEffect, useState, type ReactNode } from "react";
import { useQueries } from "@tanstack/react-query";
import type { HttpClient } from "@/api/http";
import { queryKeys } from "@/api/query-keys";
import {
  fetchAllPlayers,
  fetchSeasons,
  fetchTeams,
  fetchTournaments,
  toPlayer,
  toSeason,
  toTeam,
  toTournament,
} from "@/api/league-reads";
import { toMatch } from "@/api/derived-reads";
import { fetchAllMatches } from "@/api/league-writes";
import type { LeagueData } from "./persistence";
import { errorText, RemoteStatusContext, type RemoteStatus } from "./remote-status";

export type RemoteReads = Pick<
  LeagueData,
  "teams" | "players" | "seasons" | "tournaments" | "matches"
>;

/**
 * Modo api: lee del backend equipos, jugadores, temporadas y torneos y los entrega al store, para que
 * las pantallas existentes los muestren sin cambios. `viewer` separa la caché por sesión (lo visible
 * depende de los permisos del usuario) y vuelve a leer al ingresar o salir.
 */
export function ApiLeagueSync({
  http,
  viewer,
  apply,
  children,
}: {
  http: HttpClient;
  viewer: string;
  apply: (data: RemoteReads) => void;
  children: ReactNode;
}) {
  const [teams, players, seasons, tournaments, matches] = useQueries({
    queries: [
      { queryKey: queryKeys.teams.all, queryFn: () => fetchTeams(http) },
      { queryKey: queryKeys.players.list({}, viewer), queryFn: () => fetchAllPlayers(http) },
      { queryKey: queryKeys.seasons.all, queryFn: () => fetchSeasons(http) },
      { queryKey: queryKeys.tournaments.list({}, viewer), queryFn: () => fetchTournaments(http) },
      { queryKey: queryKeys.matches.list({}, viewer), queryFn: () => fetchAllMatches(http) },
    ],
  });
  const all = [teams, players, seasons, tournaments, matches];
  // Sesión cuyos datos ya están en el store: hasta entonces la página no se muestra. Las relecturas
  // posteriores la actualizan sin desmontarla.
  const [applied, setApplied] = useState<string>();

  useEffect(() => {
    if (teams.data && players.data && seasons.data && tournaments.data && matches.data) {
      apply({
        teams: teams.data.map(toTeam),
        players: players.data.map(toPlayer),
        seasons: seasons.data.map(toSeason),
        tournaments: tournaments.data.map(toTournament),
        matches: matches.data.map(toMatch),
      });
      setApplied(viewer);
    }
  }, [apply, viewer, teams.data, players.data, seasons.data, tournaments.data, matches.data]);

  const failed = all.find((q) => q.isLoadingError);
  const status: RemoteStatus = {
    status: failed ? "error" : applied === viewer ? "ready" : "loading",
    error: failed ? errorText(failed.error) : undefined,
    retry: () => {
      for (const q of all) if (q.isError) void q.refetch();
    },
  };
  return <RemoteStatusContext.Provider value={status}>{children}</RemoteStatusContext.Provider>;
}
