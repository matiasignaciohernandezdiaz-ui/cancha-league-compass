// Matriz de permisos (funciones puras).
// IMPORTANTE: en el frontend esto es solo experiencia de uso. La seguridad real (autenticación,
// autorización por endpoint y propiedad del recurso) debe aplicarla el backend con la misma matriz.
import type { Match, Role, Tournament, User, UserRole } from "./types";

export type Action =
  | "team.create"
  | "team.edit" // ctx.teamId
  | "team.delete"
  | "player.create" // ctx.teamId (equipo destino)
  | "player.edit" // ctx.teamId (equipo actual) y ctx.targetTeamId (equipo destino)
  | "player.delete" // ctx.teamId
  | "competition.manage" // torneos, temporadas, inscripciones, estados, grupos, calendarios
  | "match.schedule" // programar, reprogramar, eliminar, asignar árbitro
  | "match.squad" // ctx.match + ctx.teamId (lado)
  | "match.operate" // ctx.match: estados, eventos, penales, observaciones
  | "discipline.manage" // sanciones y multas
  | "fines.view" // ctx.teamId (equipo de la multa)
  | "personal.view" // ctx.teamId (equipo del jugador): fecha de nacimiento y edad
  | "notes.view" // observaciones de los partidos
  | "tournament.viewDraft" // torneos en borrador (no públicos)
  | "users.manage"
  | "demo.reset"; // restablecer los datos de demostración (solo administrador)

/** Quién actúa: el usuario de la sesión (o nadie = visitante) y sus roles. */
export interface Actor {
  user?: User | undefined;
  roles: Role[];
}
export interface PermissionContext {
  teamId?: string | undefined;
  targetTeamId?: string | undefined;
  match?: Pick<Match, "refereeId"> | undefined;
}

export const roleLabel: Record<Role, string> = {
  admin: "Administrador",
  organizador: "Organizador",
  delegado: "Delegado",
  arbitro: "Árbitro/Planillero",
  publico: "Público",
};
export const allRoles = Object.keys(roleLabel) as Role[];

export const rolesOf = (userId: string | undefined, userRoles: UserRole[]): Role[] =>
  userId ? userRoles.filter((r) => r.userId === userId).map((r) => r.role) : [];

/** Actor a partir de la sesión. Sin sesión o con usuario inactivo actúa como Público. */
export function actorOf(user: User | undefined, userRoles: UserRole[]): Actor {
  if (!user || !user.active) return { roles: ["publico"] };
  const roles = rolesOf(user.id, userRoles);
  return { user, roles: roles.length ? roles : ["publico"] };
}

const STAFF: Action[] = [
  "team.create",
  "team.edit",
  "team.delete",
  "player.create",
  "player.edit",
  "player.delete",
  "competition.manage",
  "match.schedule",
  "match.squad",
  "match.operate",
  "discipline.manage",
  "fines.view",
  "personal.view",
  "notes.view",
  "tournament.viewDraft",
];

/** Permiso de un solo rol, aplicando las restricciones de propiedad. */
function roleCan(role: Role, a: Action, ctx: PermissionContext, user: User | undefined): boolean {
  switch (role) {
    case "admin":
      return true;
    case "organizador":
      return STAFF.includes(a);
    case "delegado": {
      const own = (id: string | undefined) => !!user?.teamId && id === user.teamId;
      if (a === "team.edit" || a === "player.delete") return own(ctx.teamId);
      if (a === "player.create") return own(ctx.teamId);
      if (a === "player.edit") return own(ctx.teamId) && own(ctx.targetTeamId ?? ctx.teamId);
      if (a === "match.squad" || a === "fines.view" || a === "personal.view")
        return own(ctx.teamId);
      return a === "notes.view";
    }
    case "arbitro": {
      const assigned = !!user && ctx.match?.refereeId === user.id;
      if (a === "match.operate" || a === "match.squad") return assigned;
      return a === "notes.view";
    }
    case "publico":
      return false;
  }
}

/**
 * ¿Puede el actor realizar la acción? Los roles se combinan (basta uno que lo permita),
 * pero cada rol conserva sus restricciones de propiedad (equipo propio, partido asignado).
 */
export function can(actor: Actor, action: Action, ctx: PermissionContext = {}): boolean {
  return actor.roles.some((r) => roleCan(r, action, ctx, actor.user));
}

/** Torneos visibles: los borradores no son públicos. */
export const visibleTournament = (actor: Actor, t: Pick<Tournament, "status">) =>
  t.status !== "borrador" || can(actor, "tournament.viewDraft");

export const DENIED = "No tienes permiso para realizar esta acción.";
