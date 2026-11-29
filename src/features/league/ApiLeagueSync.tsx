import { useEffect, useState, type ReactNode } from "react";
import { useQueries } from "@tanstack/react-query";
import type { HttpClient } from "@/api/http";
import { ApiError, statusMessage } from "@/api/errors";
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
import type { LeagueData } from "./persistence";
import { RemoteStatusContext, type RemoteStatus } from "./remote-status";

export type RemoteReads = Pick<LeagueData, "teams" | "players" | "seasons" | "tournaments">;

const errorText = (e: unknown) =>
  e instanceof ApiError
    ? (statusMessage[e.status] ?? statusMessage[500]!)
    : "No se pudo conectar con el servidor. Revisa tu conexión e intenta de nuevo.";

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
  const [teams, players, seasons, tournaments] = useQueries({
    queries: [
      { queryKey: queryKeys.teams.all, queryFn: () => fetchTeams(http) },
      { queryKey: queryKeys.players.list({}, viewer), queryFn: () => fetchAllPlayers(http) },
      { queryKey: queryKeys.seasons.all, queryFn: () => fetchSeasons(http) },
      { queryKey: queryKeys.tournaments.list({}, viewer), queryFn: () => fetchTournaments(http) },
    ],
  });
  const all = [teams, players, seasons, tournaments];
  // Resultados ya entregados al store: hasta entonces la página no se muestra (sin un instante vacío).
  const [applied, setApplied] = useState<readonly unknown[]>([]);
  const current = [teams.data, players.data, seasons.data, tournaments.data];
  const inStore = current.every((d, i) => d !== undefined && d === applied[i]);

  useEffect(() => {
    if (teams.data && players.data && seasons.data && tournaments.data) {
      apply({
        teams: teams.data.map(toTeam),
        players: players.data.map(toPlayer),
        seasons: seasons.data.map(toSeason),
        tournaments: tournaments.data.map(toTournament),
      });
      setApplied([teams.data, players.data, seasons.data, tournaments.data]);
    }
  }, [apply, teams.data, players.data, seasons.data, tournaments.data]);

  const failed = all.find((q) => q.isError);
  const status: RemoteStatus = {
    status: failed ? "error" : inStore ? "ready" : "loading",
    error: failed ? errorText(failed.error) : undefined,
    retry: () => {
      for (const q of all) if (q.isError) void q.refetch();
    },
  };
  return <RemoteStatusContext.Provider value={status}>{children}</RemoteStatusContext.Provider>;
}
