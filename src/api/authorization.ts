// Matriz de autorización que el SERVIDOR debe aplicar (la del frontend es solo de interfaz).
// Es la traducción declarativa de permissions.ts; un test comprueba que ambas coinciden.
//   "si"       = permitido siempre
//   "propio"   = solo sobre el equipo del delegado (User.teamId)
//   "asignado" = solo en partidos donde Match.refereeId = usuario
//   "no"       = denegado (403)
// Un usuario con varios roles suma permisos; cada rol conserva su restricción.
// Usuario inactivo o sin sesión = Público.
import type { Action } from "@/features/league/permissions";
import type { Role } from "@/features/league/types";

export type Grant = "si" | "propio" | "asignado" | "no";

export const ACTION_LABEL: Record<Action, string> = {
  "team.create": "Crear equipo",
  "team.edit": "Editar equipo",
  "team.delete": "Eliminar equipo",
  "player.create": "Registrar jugador",
  "player.edit": "Editar o transferir jugador",
  "player.delete": "Eliminar jugador",
  "competition.manage": "Temporadas, torneos, inscripciones, grupos y calendarios",
  "match.schedule": "Programar, reprogramar, eliminar partidos y asignar árbitro",
  "match.squad": "Convocatorias",
  "match.operate": "Estados, eventos, penales y observaciones del partido",
  "discipline.manage": "Gestionar sanciones manuales y multas",
  "fines.view": "Ver multas",
  "personal.view": "Ver fecha de nacimiento y edad",
  "notes.view": "Ver observaciones de partidos",
  "tournament.viewDraft": "Ver torneos en borrador",
  "users.manage": "Gestionar usuarios y roles",
  "demo.reset": "Restablecer datos de demostración (solo demo)",
};

const all = (g: Grant): Record<Role, Grant> => ({
  admin: g,
  organizador: g,
  delegado: g,
  arbitro: g,
  publico: g,
});
const staff = (delegado: Grant = "no", arbitro: Grant = "no"): Record<Role, Grant> => ({
  admin: "si",
  organizador: "si",
  delegado,
  arbitro,
  publico: "no",
});

export const AUTHORIZATION_MATRIX: Record<Action, Record<Role, Grant>> = {
  "team.create": staff(),
  "team.edit": staff("propio"),
  "team.delete": staff(),
  "player.create": staff("propio"),
  "player.edit": staff("propio"),
  "player.delete": staff("propio"),
  "competition.manage": staff(),
  "match.schedule": staff(),
  "match.squad": staff("propio", "asignado"),
  "match.operate": staff("no", "asignado"),
  "discipline.manage": staff(),
  "fines.view": staff("propio"),
  "personal.view": staff("propio"),
  "notes.view": staff("si", "si"),
  "tournament.viewDraft": staff(),
  "users.manage": { ...all("no"), admin: "si" },
  "demo.reset": { ...all("no"), admin: "si" },
};
