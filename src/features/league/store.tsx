import { createContext, useContext, useMemo, useState, type ReactNode } from "react";
import { shortCode, validateTeam } from "@/features/teams/validation";
import {
  initialMatches,
  initialPlayers,
  initialSeasons,
  initialTeams,
  initialTournaments,
} from "./mock-data";
import { removeTeam } from "./selectors";
import type { Match, Player, Result, Season, TeamInput, TeamRecord, Tournament } from "./types";
import { validateMatch, validatePlayer, validateSeason, validateTournament } from "./validation";

// Estado compartido único de la liga, en memoria (se pierde al recargar).
// Cada acción es el punto donde irá la llamada REST a la API ASP.NET Core.
const uid = () => crypto.randomUUID();
const hasErrors = (e: object) => Object.keys(e).length > 0;

function useLeagueState() {
  const [teams, setTeams] = useState<TeamRecord[]>(initialTeams);
  const [players, setPlayers] = useState<Player[]>(initialPlayers);
  const [seasons, setSeasons] = useState<Season[]>(initialSeasons);
  const [tournaments, setTournaments] = useState<Tournament[]>(initialTournaments);
  const [matches, setMatches] = useState<Match[]>(initialMatches);

  const createTeam = (input: TeamInput): Result<TeamRecord> => {
    const errors = validateTeam(input, teams);
    if (hasErrors(errors)) return { ok: false, errors };
    const item: TeamRecord = {
      ...input,
      name: input.name.trim(),
      coach: input.coach.trim(),
      id: uid(),
      short: shortCode(input.name),
      createdAt: new Date().toISOString().slice(0, 10),
    };
    setTeams((p) => [item, ...p]);
    return { ok: true, item };
  };
  const updateTeam = (id: string, input: TeamInput): Result<TeamRecord> => {
    const current = teams.find((t) => t.id === id);
    if (!current) return { ok: false, errors: { name: "El equipo ya no existe." } };
    const errors = validateTeam(input, teams, id);
    if (hasErrors(errors)) return { ok: false, errors };
    const item: TeamRecord = {
      ...current,
      ...input,
      name: input.name.trim(),
      coach: input.coach.trim(),
      short: current.name === input.name.trim() ? current.short : shortCode(input.name),
    };
    setTeams((p) => p.map((t) => (t.id === id ? item : t)));
    return { ok: true, item };
  };
  /** Borra el equipo junto a sus jugadores y partidos, y lo retira de los torneos. */
  const deleteTeam = (id: string) => {
    const next = removeTeam({ teams, players, tournaments, matches }, id);
    setTeams(next.teams);
    setPlayers(next.players);
    setTournaments(next.tournaments);
    setMatches(next.matches);
  };

  const savePlayer = (input: Omit<Player, "id">, id?: string): Result<Player> => {
    const errors = validatePlayer(input, players, id);
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Player = {
      ...input,
      firstName: input.firstName.trim(),
      lastName: input.lastName.trim(),
      id: id ?? uid(),
    };
    setPlayers((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  const saveSeason = (input: Omit<Season, "id">, id?: string): Result<Season> => {
    const errors = validateSeason(input, seasons, id);
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Season = { ...input, name: input.name.trim(), id: id ?? uid() };
    setSeasons((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  const saveTournament = (input: Omit<Tournament, "id">, id?: string): Result<Tournament> => {
    const errors = validateTournament(input, tournaments, id);
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Tournament = { ...input, name: input.name.trim(), id: id ?? uid() };
    setTournaments((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [item, ...p]));
    return { ok: true, item };
  };
  const saveMatch = (input: Omit<Match, "id">, id?: string): Result<Match> => {
    const errors = validateMatch(
      input,
      tournaments.find((t) => t.id === input.tournamentId),
    );
    if (hasErrors(errors)) return { ok: false, errors };
    const item: Match = { ...input, id: id ?? uid() };
    setMatches((p) => (id ? p.map((x) => (x.id === id ? item : x)) : [...p, item]));
    return { ok: true, item };
  };

  const toggleInscription = (tournamentId: string, teamId: string) =>
    setTournaments((p) =>
      p.map((t) =>
        t.id !== tournamentId
          ? t
          : {
              ...t,
              teamIds: t.teamIds.includes(teamId)
                ? t.teamIds.filter((x) => x !== teamId)
                : [...t.teamIds, teamId],
            },
      ),
    );

  return {
    teams,
    players,
    seasons,
    tournaments,
    matches,
    getTeam: (id: string) => teams.find((t) => t.id === id),
    createTeam,
    updateTeam,
    deleteTeam,
    savePlayer,
    saveSeason,
    saveTournament,
    saveMatch,
    toggleInscription,
    deletePlayer: (id: string) => setPlayers((p) => p.filter((x) => x.id !== id)),
    deleteSeason: (id: string) => setSeasons((p) => p.filter((x) => x.id !== id)),
    deleteTournament: (id: string) => {
      setTournaments((p) => p.filter((x) => x.id !== id));
      setMatches((p) => p.filter((m) => m.tournamentId !== id));
    },
    deleteMatch: (id: string) => setMatches((p) => p.filter((x) => x.id !== id)),
  };
}

type League = ReturnType<typeof useLeagueState>;
const LeagueContext = createContext<League | null>(null);

export function LeagueProvider({ children }: { children: ReactNode }) {
  const state = useLeagueState();
  return <LeagueContext.Provider value={state}>{children}</LeagueContext.Provider>;
}

export function useLeague() {
  const ctx = useContext(LeagueContext);
  if (!ctx) throw new Error("useLeague debe usarse dentro de LeagueProvider");
  return ctx;
}

/** Utilidades de lectura relacional. */
export function useLookups() {
  const { seasons, tournaments } = useLeague();
  return useMemo(
    () => ({
      season: (id: string) => seasons.find((s) => s.id === id),
      tournament: (id: string) => tournaments.find((t) => t.id === id),
    }),
    [seasons, tournaments],
  );
}
