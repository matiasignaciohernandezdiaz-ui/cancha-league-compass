// DATOS DE DEMOSTRACIÓN — única semilla de la app. Se reemplazará por la API REST.
// No hay persistencia en servidor. Los id son GUID fijos para que el modelo sea idéntico al de SQL Server.
import { withSyncedScore } from "./match-rules";
import type {
  Fine,
  Sanction,
  Match,
  MatchEvent,
  Player,
  Position,
  Season,
  TeamRecord,
  Tournament,
  User,
  UserRole,
} from "./types";

/** GUID fijo y legible: tipo de entidad + correlativo. */
const seedId = (kind: number, n: number) =>
  `${kind.toString(16).padStart(8, "0")}-0000-4000-8000-${n.toString(16).padStart(12, "0")}`;
const TEAM = 1,
  PLAYER = 2,
  SEASON = 3,
  TOURNAMENT = 4,
  MATCH = 5;

const T = {
  halcones: seedId(TEAM, 1),
  andes: seedId(TEAM, 2),
  cordillera: seedId(TEAM, 3),
  pacifico: seedId(TEAM, 4),
  unionSur: seedId(TEAM, 5),
  estrella: seedId(TEAM, 6),
};

export const initialTeams: TeamRecord[] = [
  {
    id: T.halcones,
    name: "Halcones FC",
    short: "HAL",
    color: "oklch(0.82 0.21 147)",
    coach: "Rodrigo Fuentes",
    description: "Campeón del Clausura 2025. Juego ofensivo y presión alta.",
    createdAt: "2019-03-12",
    status: "activo",
  },
  {
    id: T.andes,
    name: "Deportivo Andes",
    short: "AND",
    color: "oklch(0.55 0.21 290)",
    coach: "Marcela Rojas",
    description: "Club de barrio con fuerte cantera juvenil.",
    createdAt: "2020-07-01",
    status: "activo",
  },
  {
    id: T.cordillera,
    name: "Real Cordillera",
    short: "COR",
    color: "oklch(0.7 0.15 230)",
    coach: "Andrés Muñoz",
    description: "Equipo histórico de la liga, fundado por exjugadores universitarios.",
    createdAt: "2018-01-20",
    status: "activo",
  },
  {
    id: T.pacifico,
    name: "Atlético Pacífico",
    short: "PAC",
    color: "oklch(0.75 0.16 60)",
    coach: "Felipe Soto",
    description: "Equipo de la zona costera, sólido en defensa.",
    createdAt: "2021-04-15",
    status: "activo",
  },
  {
    id: T.unionSur,
    name: "Unión Sur",
    short: "UNS",
    color: "oklch(0.65 0.2 25)",
    coach: "Camila Vera",
    description: "En reconstrucción tras cambio de cuerpo técnico.",
    createdAt: "2022-02-08",
    status: "suspendido",
  },
  {
    id: T.estrella,
    name: "Club Estrella",
    short: "EST",
    color: "oklch(0.85 0.15 95)",
    coach: "Jorge Pizarro",
    description: "El equipo más joven de la liga.",
    createdAt: "2023-09-30",
    status: "activo",
  },
];

const S2025 = seedId(SEASON, 1),
  S2026 = seedId(SEASON, 2);

export const initialSeasons: Season[] = [
  {
    id: S2025,
    name: "Temporada 2025",
    startDate: "2025-03-01",
    endDate: "2025-12-15",
    status: "finalizada",
  },
  {
    id: S2026,
    name: "Temporada 2026",
    startDate: "2026-03-01",
    endDate: "2026-12-20",
    status: "en-curso",
  },
];

const allTeamIds = initialTeams.map((t) => t.id);
const APERTURA = seedId(TOURNAMENT, 1),
  COPA = seedId(TOURNAMENT, 2);

export const initialTournaments: Tournament[] = [
  {
    id: APERTURA,
    name: "Apertura 2026",
    description: "Torneo de liga todos contra todos, una rueda.",
    seasonId: S2026,
    format: "liga",
    startDate: "2026-09-05",
    endDate: "2026-12-12",
    status: "en-curso",
    teamIds: allTeamIds,
  },
  {
    id: COPA,
    name: "Copa Vecinal",
    description: "Copa de eliminación directa entre clubes del sector.",
    seasonId: S2026,
    format: "eliminacion",
    startDate: "2026-10-10",
    endDate: "2026-12-19",
    status: "en-curso",
    teamIds: [T.halcones, T.andes, T.cordillera, T.estrella],
  },
  {
    id: seedId(TOURNAMENT, 3),
    name: "Clausura 2025",
    description: "Segundo torneo de la temporada 2025.",
    seasonId: S2025,
    format: "liga",
    startDate: "2025-08-01",
    endDate: "2025-12-10",
    status: "finalizado",
    teamIds: allTeamIds,
  },
  {
    id: seedId(TOURNAMENT, 4),
    name: "Torneo de Verano",
    description: "Torneo corto de pretemporada.",
    seasonId: S2026,
    format: "eliminacion",
    startDate: "2027-01-08",
    endDate: "2027-02-20",
    status: "inscripciones",
    teamIds: [T.halcones, T.pacifico],
  },
];

// Apertura: todos contra todos (5 fechas). Fechas 1-4 jugadas, fecha 5 programada.
const pairsByRound: [string, string][][] = [
  [
    [T.halcones, T.estrella],
    [T.andes, T.unionSur],
    [T.cordillera, T.pacifico],
  ],
  [
    [T.estrella, T.pacifico],
    [T.unionSur, T.cordillera],
    [T.halcones, T.andes],
  ],
  [
    [T.andes, T.estrella],
    [T.cordillera, T.halcones],
    [T.pacifico, T.unionSur],
  ],
  [
    [T.estrella, T.unionSur],
    [T.halcones, T.pacifico],
    [T.andes, T.cordillera],
  ],
  [
    [T.cordillera, T.estrella],
    [T.pacifico, T.andes],
    [T.unionSur, T.halcones],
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
const EVENT = 6;

/** Partidos base (sin convocatoria ni eventos). Los marcadores de `scores` se convierten en eventos de gol. */
const baseMatches: Match[] = [
  ...pairsByRound.flatMap((pairs, r) =>
    pairs.map(([h, a], i): Match => ({
      id: seedId(MATCH, r * 3 + i + 1),
      tournamentId: APERTURA,
      stage: "liga",
      round: r + 1,
      homeId: h,
      awayId: a,
      date: roundDate[r]!,
      time: ["11:00", "16:00", "18:30"][i]!,
      venue: venues[i]!,
      status: scores[r * 3 + i] ? "finalizado" : "programado",
      notes: "",
      homeSquad: [],
      awaySquad: [],
    })),
  ),
  {
    id: seedId(MATCH, 16),
    tournamentId: COPA,
    stage: "eliminatoria",
    round: 1,
    homeId: T.halcones,
    awayId: T.cordillera,
    date: "2026-11-25",
    time: "20:00",
    venue: "Complejo Norte",
    status: "programado",
    notes: "",
    homeSquad: [],
    awaySquad: [],
  },
  {
    id: seedId(MATCH, 17),
    tournamentId: COPA,
    stage: "eliminatoria",
    round: 1,
    homeId: T.andes,
    awayId: T.estrella,
    date: "2026-11-26",
    time: "20:00",
    venue: "Cancha Municipal 2",
    status: "programado",
    notes: "",
    homeSquad: [],
    awaySquad: [],
  },
];

// Plantillas deterministas (14 por equipo). El jugador 4 está lesionado: jugó las primeras fechas.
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
const positions: Position[] = [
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
const nationalities = [
  "Chile",
  "Chile",
  "Argentina",
  "Chile",
  "Perú",
  "Chile",
  "Colombia",
  "Chile",
  "Venezuela",
  "Uruguay",
];
const ROSTER_SIZE = 14;
const INJURED = 4;
const scorerOrder = [9, 10, 5, 9, 6, 10, 7, 9, 8, 1]; // índices de plantilla: delanteros primero
const expelled = (i: number, seed: number) => i === 7 && seed % 2 === 0;

const rosters = new Map<string, Player[]>(
  initialTeams.map((t, teamIndex) => {
    const seed = teamIndex + 1;
    const used = new Set<number>();
    return [
      t.id,
      Array.from({ length: ROSTER_SIZE }, (_, i): Player => {
        let number = i === 0 ? 1 : ((i * 7 + seed) % 29) + 2;
        while (used.has(number)) number = (number % 99) + 1; // dorsal único por equipo
        used.add(number);
        return {
          id: seedId(PLAYER, teamIndex * ROSTER_SIZE + i + 1),
          firstName: first[(i + seed * 3) % first.length]!,
          lastName: last[(i * 5 + seed) % last.length]!,
          teamId: t.id,
          position: positions[i % positions.length]!,
          number,
          birthDate: `${1990 + ((i * 3) % 14)}-0${(i % 9) + 1}-1${i % 9}`,
          nationality: nationalities[(i * 3 + seed) % nationalities.length]!,
          // Expulsado en su último partido → suspendido.
          status: i === INJURED ? "lesionado" : expelled(i, seed) ? "suspendido" : "activo",
        };
      }),
    ];
  }),
);

export const initialPlayers: Player[] = [...rosters.values()].flat();

// Convocatorias y eventos de los partidos jugados, coherentes con los marcadores.
const played = baseMatches.filter((m) => m.status === "finalizado");
const playedCount = new Map<string, number>(); // partidos jugados por equipo hasta el momento
const totalPlayed = (teamId: string) =>
  played.filter((m) => m.homeId === teamId || m.awayId === teamId).length;
const goalCount = new Map<string, number>();
const events: MatchEvent[] = [];
let eventSeq = 0;
const addEvent = (e: Omit<MatchEvent, "id">) =>
  events.push({ ...e, id: seedId(EVENT, ++eventSeq) });

const squads = new Map<string, { home: string[]; away: string[] }>();
played.forEach((m, k) => {
  const side = (teamId: string, goals: number, sideIndex: number) => {
    const seed = initialTeams.findIndex((t) => t.id === teamId) + 1;
    const roster = rosters.get(teamId)!;
    const nth = playedCount.get(teamId) ?? 0;
    playedCount.set(teamId, nth + 1);
    const squad = roster
      .filter((_, i) => i !== INJURED || nth < totalPlayed(teamId) - 2)
      .map((p) => p.id);
    for (let g = 0; g < goals; g++) {
      const c = goalCount.get(teamId) ?? 0;
      goalCount.set(teamId, c + 1);
      const scorer = roster[scorerOrder[(c + seed) % scorerOrder.length]!]!;
      let assist = roster[scorerOrder[(c + seed + 3) % scorerOrder.length]!]!;
      if (assist.id === scorer.id)
        assist = roster[scorerOrder[(c + seed + 4) % scorerOrder.length]!]!;
      addEvent({
        matchId: m.id,
        type: "gol",
        minute: 5 + ((k * 37 + g * 23 + sideIndex * 11) % 85),
        teamId,
        playerId: scorer.id,
        assistPlayerId: assist.id === scorer.id ? undefined : assist.id,
      });
    }
    roster.forEach((p, i) => {
      if (nth === 0 && (i + seed) % 4 === 0)
        addEvent({ matchId: m.id, type: "amarilla", minute: 30 + i, teamId, playerId: p.id });
      if (nth === totalPlayed(teamId) - 1 && expelled(i, seed))
        addEvent({ matchId: m.id, type: "roja", minute: 90, teamId, playerId: p.id });
    });
    return squad;
  };
  const [hg, ag] = scores[k]!;
  squads.set(m.id, { home: side(m.homeId, hg!, 0), away: side(m.awayId, ag!, 1) });
});

export const initialEvents: MatchEvent[] = events;

// Usuarios de demostración (sin contraseñas; correos ficticios). Ver permissions.ts.
const USER = 7;
const U = {
  admin: seedId(USER, 1),
  organizadora: seedId(USER, 2),
  delegado: seedId(USER, 3),
  arbitro: seedId(USER, 4),
  visitante: seedId(USER, 5),
  multirol: seedId(USER, 6),
  inactivo: seedId(USER, 7),
};

export const initialUsers: User[] = [
  { id: U.admin, name: "Ignacio Torres", email: "admin@ejemplo.cl", active: true, preferences: {} },
  {
    id: U.organizadora,
    name: "Paula Méndez",
    email: "organizacion@ejemplo.cl",
    active: true,
    preferences: {},
  },
  {
    id: U.delegado,
    name: "Carlos Díaz",
    email: "delegado.halcones@ejemplo.cl",
    active: true,
    teamId: T.halcones,
    preferences: {},
  },
  {
    id: U.arbitro,
    name: "Rodrigo Silva",
    email: "arbitro@ejemplo.cl",
    active: true,
    preferences: {},
  },
  {
    id: U.visitante,
    name: "Visitante",
    email: "visitante@ejemplo.cl",
    active: true,
    preferences: {},
  },
  {
    id: U.multirol,
    name: "Andrea Vidal",
    email: "andrea.vidal@ejemplo.cl",
    active: true,
    teamId: T.andes,
    preferences: {},
  },
  {
    id: U.inactivo,
    name: "Usuario inactivo",
    email: "inactivo@ejemplo.cl",
    active: false,
    preferences: {},
  },
];

export const initialUserRoles: UserRole[] = [
  { userId: U.admin, role: "admin" },
  { userId: U.organizadora, role: "organizador" },
  { userId: U.delegado, role: "delegado" },
  { userId: U.arbitro, role: "arbitro" },
  { userId: U.visitante, role: "publico" },
  { userId: U.multirol, role: "delegado" },
  { userId: U.multirol, role: "arbitro" },
  { userId: U.inactivo, role: "organizador" },
];

/** Usuario con el que arranca la sesión de demostración. */
export const DEMO_START_USER = U.admin;

// Árbitros asignados a partidos pendientes: Rodrigo dirige la fecha 5 del Apertura y una semifinal;
// Andrea (delegada de Andes y árbitra) dirige la otra semifinal.
const refereeOf = (m: Match) =>
  m.tournamentId === APERTURA && m.round === 5
    ? U.arbitro
    : m.id === seedId(MATCH, 16)
      ? U.arbitro
      : m.id === seedId(MATCH, 17)
        ? U.multirol
        : undefined;

export const initialMatches: Match[] = baseMatches.map((m) => {
  const s = squads.get(m.id);
  return withSyncedScore(
    { ...m, homeSquad: s?.home ?? [], awaySquad: s?.away ?? [], refereeId: refereeOf(m) },
    initialEvents,
  );
});

// Disciplina de demostración (manual). Las sanciones automáticas se siguen calculando desde eventos.
const SANCTION = 8,
  FINE = 9;
const playerOf = (team: string, i: number) => rosters.get(team)![i]!.id;
export const initialSanctions: Sanction[] = [
  {
    id: seedId(SANCTION, 1),
    playerId: playerOf(T.andes, 3),
    teamId: T.andes,
    tournamentId: APERTURA,
    matches: 2,
    reason: "Conducta antideportiva al término del partido",
    date: "2026-11-14",
  },
];
export const initialFines: Fine[] = [
  {
    id: seedId(FINE, 1),
    playerId: playerOf(T.halcones, 5),
    amount: 15000,
    reason: "Agresión verbal al árbitro",
    date: "2026-11-21",
    status: "pendiente",
  },
  {
    id: seedId(FINE, 2),
    teamId: T.pacifico,
    amount: 30000,
    reason: "Retraso en el inicio del partido",
    date: "2026-11-14",
    status: "pendiente",
  },
  {
    id: seedId(FINE, 3),
    teamId: T.andes,
    amount: 20000,
    reason: "Inasistencia a reunión de delegados",
    date: "2026-11-07",
    status: "pagada",
  },
];

/** Comprobación interna: los eventos reproducen los marcadores originales. */
export const seedScores = scores;
