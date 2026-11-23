import { matches, standings, teams as baseTeams } from "@/data/mock";
import type { RosterPlayer, TeamRecord, TeamRecordStats } from "./types";

const meta: Record<string, Pick<TeamRecord, "description" | "createdAt" | "status">> = {
  t1: {
    description: "Campeón del Clausura 2025. Juego ofensivo y presión alta.",
    createdAt: "2019-03-12",
    status: "activo",
  },
  t2: {
    description: "Club de barrio con fuerte cantera juvenil.",
    createdAt: "2020-07-01",
    status: "activo",
  },
  t3: {
    description: "Equipo histórico de la liga, fundado por exjugadores universitarios.",
    createdAt: "2018-01-20",
    status: "activo",
  },
  t4: {
    description: "Equipo de la zona costera, sólido en defensa.",
    createdAt: "2021-04-15",
    status: "activo",
  },
  t5: {
    description: "En reconstrucción tras cambio de cuerpo técnico.",
    createdAt: "2022-02-08",
    status: "suspendido",
  },
  t6: { description: "El equipo más joven de la liga.", createdAt: "2023-09-30", status: "activo" },
};

export const initialTeams: TeamRecord[] = baseTeams.map((t) => ({
  id: t.id,
  name: t.name,
  short: t.short,
  coach: t.coach,
  color: t.color,
  ...meta[t.id]!,
}));

const first = [
  "Matías",
  "Javier",
  "Tomás",
  "Diego",
  "Benjamín",
  "Lucas",
  "Nicolás",
  "Vicente",
  "Felipe",
  "Ignacio",
  "Cristóbal",
  "Sebastián",
  "Martín",
  "Joaquín",
  "Agustín",
  "Bastián",
];
const last = [
  "Leiva",
  "Cortés",
  "Herrera",
  "Navarro",
  "Rojas",
  "Muñoz",
  "Soto",
  "Contreras",
  "Silva",
  "Morales",
  "Reyes",
  "Fuentes",
  "Castro",
  "Vargas",
  "Pino",
  "Tapia",
];
const positions: RosterPlayer["position"][] = [
  "POR",
  "DEF",
  "DEF",
  "DEF",
  "DEF",
  "MED",
  "MED",
  "MED",
  "MED",
  "DEL",
  "DEL",
];

/** Plantilla ficticia determinista. Futuro: GET /api/teams/{id}/players */
export function rosterFor(teamId: string): RosterPlayer[] {
  const count = baseTeams.find((t) => t.id === teamId)?.players ?? 0;
  const seed = Number(teamId.replace(/\D/g, "")) || 1;
  return Array.from({ length: Math.min(count, 14) }, (_, i) => ({
    id: `${teamId}-p${i}`,
    name: `${first[(i + seed * 3) % first.length]} ${last[(i * 5 + seed) % last.length]}`,
    position: positions[i % positions.length]!,
    number: i === 0 ? 1 : ((i * 7 + seed) % 29) + 2,
    goals: positions[i % positions.length] === "DEL" ? (seed + i) % 9 : (i + seed) % 3,
  }));
}

/** Futuro: GET /api/teams/{id}/stats */
export function statsFor(teamId: string): TeamRecordStats {
  return standings.find((s) => s.teamId === teamId) ?? { pj: 0, g: 0, e: 0, p: 0, gf: 0, gc: 0 };
}

/** Asociaciones que impiden borrar sin advertencia. Futuro: viene de la API. */
export function associationsFor(teamId: string) {
  const ms = matches.filter((m) => m.homeId === teamId || m.awayId === teamId);
  return { matches: ms.length, tournaments: [...new Set(ms.map((m) => m.tournament))] };
}
