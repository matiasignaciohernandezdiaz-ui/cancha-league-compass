// Datos ficticios de demostración. Reemplazar por llamadas a la API REST (ASP.NET Core) más adelante.
export type MatchStatus = "programado" | "en-vivo" | "finalizado";

export interface Team {
  id: string;
  name: string;
  short: string;
  color: string;
  coach: string;
  players: number;
}
export interface Match {
  id: string;
  homeId: string;
  awayId: string;
  date: string;
  time: string;
  venue: string;
  status: MatchStatus;
  homeGoals?: number;
  awayGoals?: number;
  tournament: string;
}
export interface Standing {
  teamId: string;
  pj: number;
  g: number;
  e: number;
  p: number;
  gf: number;
  gc: number;
}

export const teams: Team[] = [
  {
    id: "t1",
    name: "Halcones FC",
    short: "HAL",
    color: "oklch(0.82 0.21 147)",
    coach: "Rodrigo Fuentes",
    players: 22,
  },
  {
    id: "t2",
    name: "Deportivo Andes",
    short: "AND",
    color: "oklch(0.55 0.21 290)",
    coach: "Marcela Rojas",
    players: 20,
  },
  {
    id: "t3",
    name: "Real Cordillera",
    short: "COR",
    color: "oklch(0.7 0.15 230)",
    coach: "Andrés Muñoz",
    players: 21,
  },
  {
    id: "t4",
    name: "Atlético Pacífico",
    short: "PAC",
    color: "oklch(0.75 0.16 60)",
    coach: "Felipe Soto",
    players: 19,
  },
  {
    id: "t5",
    name: "Unión Sur",
    short: "UNS",
    color: "oklch(0.65 0.2 25)",
    coach: "Camila Vera",
    players: 23,
  },
  {
    id: "t6",
    name: "Club Estrella",
    short: "EST",
    color: "oklch(0.85 0.15 95)",
    coach: "Jorge Pizarro",
    players: 18,
  },
];

export const teamById = (id: string) => teams.find((t) => t.id === id)!;

export const matches: Match[] = [
  {
    id: "m1",
    homeId: "t1",
    awayId: "t2",
    date: "2026-11-15",
    time: "16:00",
    venue: "Cancha Municipal 1",
    status: "finalizado",
    homeGoals: 3,
    awayGoals: 1,
    tournament: "Apertura 2026",
  },
  {
    id: "m2",
    homeId: "t3",
    awayId: "t4",
    date: "2026-11-15",
    time: "18:00",
    venue: "Estadio Los Robles",
    status: "finalizado",
    homeGoals: 2,
    awayGoals: 2,
    tournament: "Apertura 2026",
  },
  {
    id: "m3",
    homeId: "t5",
    awayId: "t6",
    date: "2026-11-16",
    time: "11:00",
    venue: "Complejo Norte",
    status: "finalizado",
    homeGoals: 0,
    awayGoals: 1,
    tournament: "Apertura 2026",
  },
  {
    id: "m4",
    homeId: "t2",
    awayId: "t3",
    date: "2026-11-21",
    time: "19:30",
    venue: "Cancha Municipal 1",
    status: "en-vivo",
    homeGoals: 1,
    awayGoals: 0,
    tournament: "Apertura 2026",
  },
  {
    id: "m5",
    homeId: "t4",
    awayId: "t1",
    date: "2026-11-22",
    time: "16:00",
    venue: "Estadio Los Robles",
    status: "programado",
    tournament: "Apertura 2026",
  },
  {
    id: "m6",
    homeId: "t6",
    awayId: "t2",
    date: "2026-11-22",
    time: "18:00",
    venue: "Complejo Norte",
    status: "programado",
    tournament: "Copa Vecinal",
  },
  {
    id: "m7",
    homeId: "t1",
    awayId: "t5",
    date: "2026-11-29",
    time: "12:00",
    venue: "Cancha Municipal 2",
    status: "programado",
    tournament: "Apertura 2026",
  },
];

export const standings: Standing[] = [
  { teamId: "t1", pj: 10, g: 7, e: 2, p: 1, gf: 24, gc: 9 },
  { teamId: "t3", pj: 10, g: 6, e: 3, p: 1, gf: 19, gc: 10 },
  { teamId: "t2", pj: 10, g: 5, e: 2, p: 3, gf: 17, gc: 13 },
  { teamId: "t6", pj: 10, g: 4, e: 3, p: 3, gf: 12, gc: 12 },
  { teamId: "t4", pj: 10, g: 2, e: 4, p: 4, gf: 11, gc: 16 },
  { teamId: "t5", pj: 10, g: 1, e: 2, p: 7, gf: 8, gc: 21 },
];

export const points = (s: Standing) => s.g * 3 + s.e;

export const dashboardStats = {
  teams: teams.length,
  players: teams.reduce((n, t) => n + t.players, 0),
  activeTournaments: 2,
  matchesPlayed: 58,
};

export const weeklyActivity = [
  { week: "S1", partidos: 6, goles: 17 },
  { week: "S2", partidos: 8, goles: 22 },
  { week: "S3", partidos: 7, goles: 19 },
  { week: "S4", partidos: 9, goles: 28 },
  { week: "S5", partidos: 8, goles: 24 },
  { week: "S6", partidos: 10, goles: 31 },
  { week: "S7", partidos: 10, goles: 27 },
];

export const topScorers = [
  { name: "Matías Leiva", teamId: "t1", goals: 11 },
  { name: "Javier Cortés", teamId: "t3", goals: 9 },
  { name: "Tomás Herrera", teamId: "t2", goals: 8 },
  { name: "Diego Navarro", teamId: "t6", goals: 6 },
];
