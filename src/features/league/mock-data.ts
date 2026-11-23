// DATOS DE DEMOSTRACIÓN — se reemplazarán por la API REST. No hay persistencia en servidor.
import { initialTeams, rosterFor } from "@/features/teams/mock-data";
import type { Match, Player, Season, Tournament } from "./types";

export const initialSeasons: Season[] = [
  {
    id: "s2025",
    name: "Temporada 2025",
    startDate: "2025-03-01",
    endDate: "2025-12-15",
    status: "finalizada",
  },
  {
    id: "s2026",
    name: "Temporada 2026",
    startDate: "2026-03-01",
    endDate: "2026-12-20",
    status: "en-curso",
  },
];

const ids = initialTeams.map((t) => t.id);

export const initialTournaments: Tournament[] = [
  {
    id: "tr1",
    name: "Apertura 2026",
    description: "Torneo de liga todos contra todos, una rueda.",
    seasonId: "s2026",
    format: "liga",
    startDate: "2026-09-05",
    endDate: "2026-12-12",
    status: "en-curso",
    teamIds: ids,
  },
  {
    id: "tr2",
    name: "Copa Vecinal",
    description: "Copa de eliminación directa entre clubes del sector.",
    seasonId: "s2026",
    format: "copa",
    startDate: "2026-10-10",
    endDate: "2026-12-19",
    status: "en-curso",
    teamIds: ["t1", "t2", "t3", "t6"],
  },
  {
    id: "tr3",
    name: "Clausura 2025",
    description: "Segundo torneo de la temporada 2025.",
    seasonId: "s2025",
    format: "liga",
    startDate: "2025-08-01",
    endDate: "2025-12-10",
    status: "finalizado",
    teamIds: ids,
  },
  {
    id: "tr4",
    name: "Torneo de Verano",
    description: "Torneo corto de pretemporada.",
    seasonId: "s2026",
    format: "copa",
    startDate: "2027-01-08",
    endDate: "2027-02-20",
    status: "inscripciones",
    teamIds: ["t1", "t4"],
  },
];

const players: Player[] = initialTeams.flatMap((t) =>
  rosterFor(t.id).map((r, i) => {
    const [firstName = "", lastName = ""] = r.name.split(" ");
    return {
      id: r.id,
      firstName,
      lastName,
      teamId: t.id,
      position: r.position,
      number: r.number,
      birthDate: `${1990 + ((i * 3) % 14)}-0${(i % 9) + 1}-1${i % 9}`,
      status: i === 4 ? "lesionado" : "activo",
      stats: {
        matches: 6 + (i % 5),
        goals: r.goals,
        assists: (i * 2) % 5,
        yellow: i % 3,
        red: i === 7 ? 1 : 0,
      },
    };
  }),
);
// Evita números repetidos dentro de un equipo (los datos generados podían chocar).
for (const tid of ids) {
  const used = new Set<number>();
  for (const p of players.filter((x) => x.teamId === tid)) {
    while (used.has(p.number)) p.number = (p.number % 99) + 1;
    used.add(p.number);
  }
}
export const initialPlayers = players;

// Apertura: todos contra todos (5 fechas). Fechas 1-4 jugadas, fecha 5 programada.
const pairsByRound = [
  [
    ["t1", "t6"],
    ["t2", "t5"],
    ["t3", "t4"],
  ],
  [
    ["t6", "t4"],
    ["t5", "t3"],
    ["t1", "t2"],
  ],
  [
    ["t2", "t6"],
    ["t3", "t1"],
    ["t4", "t5"],
  ],
  [
    ["t6", "t5"],
    ["t1", "t4"],
    ["t2", "t3"],
  ],
  [
    ["t3", "t6"],
    ["t4", "t2"],
    ["t5", "t1"],
  ],
];
const scores = [
  [3, 0],
  [1, 1],
  [2, 2],
  [1, 0],
  [0, 2],
  [3, 1],
  [2, 1],
  [1, 3],
  [2, 0],
  [0, 0],
  [2, 1],
  [1, 2],
];
const venues = ["Cancha Municipal 1", "Estadio Los Robles", "Complejo Norte"];
const roundDate = ["2026-10-31", "2026-11-07", "2026-11-14", "2026-11-21", "2026-11-28"];

export const initialMatches: Match[] = [
  ...pairsByRound.flatMap((pairs, r) =>
    pairs.map(([h, a], i): Match => {
      const k = r * 3 + i,
        s = scores[k];
      return {
        id: `m${k + 1}`,
        tournamentId: "tr1",
        round: r + 1,
        homeId: h!,
        awayId: a!,
        date: roundDate[r]!,
        time: ["11:00", "16:00", "18:30"][i]!,
        venue: venues[i]!,
        status: s ? "finalizado" : "programado",
        homeGoals: s?.[0],
        awayGoals: s?.[1],
      };
    }),
  ),
  {
    id: "m16",
    tournamentId: "tr2",
    round: 1,
    homeId: "t1",
    awayId: "t3",
    date: "2026-11-25",
    time: "20:00",
    venue: "Complejo Norte",
    status: "programado",
  },
  {
    id: "m17",
    tournamentId: "tr2",
    round: 1,
    homeId: "t2",
    awayId: "t6",
    date: "2026-11-26",
    time: "20:00",
    venue: "Cancha Municipal 2",
    status: "programado",
  },
];
