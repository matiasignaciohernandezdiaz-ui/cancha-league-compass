import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from "react";
import { initialTeams } from "./mock-data";
import type { TeamInput, TeamRecord } from "./types";
import { shortCode, validateTeam, type TeamErrors } from "./validation";

// Estado compartido local. Para conectar la API, reemplazar el cuerpo de estas acciones por llamadas REST.
type Result = { ok: true; team: TeamRecord } | { ok: false; errors: TeamErrors };

interface TeamsContextValue {
  teams: TeamRecord[];
  getTeam: (id: string) => TeamRecord | undefined;
  createTeam: (input: TeamInput) => Result;
  updateTeam: (id: string, input: TeamInput) => Result;
  deleteTeam: (id: string) => void;
}

const TeamsContext = createContext<TeamsContextValue | null>(null);

export function TeamsProvider({ children }: { children: ReactNode }) {
  const [teams, setTeams] = useState<TeamRecord[]>(initialTeams);

  const createTeam = useCallback(
    (input: TeamInput): Result => {
      const errors = validateTeam(input, teams);
      if (Object.keys(errors).length) return { ok: false, errors };
      const team: TeamRecord = {
        ...input,
        name: input.name.trim(),
        coach: input.coach.trim(),
        id: crypto.randomUUID(),
        short: shortCode(input.name),
        createdAt: new Date().toISOString().slice(0, 10),
      };
      setTeams((prev) => [team, ...prev]);
      return { ok: true, team };
    },
    [teams],
  );

  const updateTeam = useCallback(
    (id: string, input: TeamInput): Result => {
      const current = teams.find((t) => t.id === id);
      if (!current) return { ok: false, errors: { name: "El equipo ya no existe." } };
      const errors = validateTeam(input, teams, id);
      if (Object.keys(errors).length) return { ok: false, errors };
      const team: TeamRecord = {
        ...current,
        ...input,
        name: input.name.trim(),
        coach: input.coach.trim(),
        short: current.name === input.name.trim() ? current.short : shortCode(input.name),
      };
      setTeams((prev) => prev.map((t) => (t.id === id ? team : t)));
      return { ok: true, team };
    },
    [teams],
  );

  const deleteTeam = useCallback(
    (id: string) => setTeams((prev) => prev.filter((t) => t.id !== id)),
    [],
  );
  const getTeam = useCallback((id: string) => teams.find((t) => t.id === id), [teams]);

  const value = useMemo(
    () => ({ teams, getTeam, createTeam, updateTeam, deleteTeam }),
    [teams, getTeam, createTeam, updateTeam, deleteTeam],
  );
  return <TeamsContext.Provider value={value}>{children}</TeamsContext.Provider>;
}

export function useTeams() {
  const ctx = useContext(TeamsContext);
  if (!ctx) throw new Error("useTeams debe usarse dentro de TeamsProvider");
  return ctx;
}
