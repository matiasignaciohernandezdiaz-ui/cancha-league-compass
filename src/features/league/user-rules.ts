// Reglas de usuarios (funciones puras). El backend deberá aplicar las mismas.
import { norm } from "./validation";
import type { Errors, Role, TeamRecord, User, UserRole } from "./types";

export type UserInput = Omit<User, "id" | "preferences"> & { roles: Role[] };
export type UserErrors = Errors<UserInput>;

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** Administradores activos tras aplicar un cambio hipotético. */
export function activeAdmins(users: User[], userRoles: UserRole[]) {
  return users.filter(
    (u) => u.active && userRoles.some((r) => r.userId === u.id && r.role === "admin"),
  );
}

export function validateUser(
  input: UserInput,
  ctx: { users: User[]; userRoles: UserRole[]; teams: TeamRecord[] },
  editingId?: string,
): UserErrors {
  const e: UserErrors = {};
  const name = input.name.trim();
  if (!name) e.name = "El nombre es obligatorio.";
  else if (name.length > 60) e.name = "Máximo 60 caracteres.";
  const email = input.email.trim();
  if (!email) e.email = "El correo es obligatorio.";
  else if (!EMAIL.test(email) || email.length > 120) e.email = "Correo no válido.";
  else if (ctx.users.some((u) => u.id !== editingId && norm(u.email) === norm(email)))
    e.email = "Ya existe un usuario con ese correo.";
  if (input.roles.length === 0) e.roles = "Asigna al menos un rol.";
  if (input.roles.includes("delegado")) {
    if (!input.teamId) e.teamId = "El delegado necesita un equipo.";
    else if (!ctx.teams.some((t) => t.id === input.teamId)) e.teamId = "Selecciona un equipo.";
  }
  // Siempre debe quedar al menos un administrador activo.
  const id = editingId ?? "__nuevo__";
  const users = [
    ...ctx.users.filter((u) => u.id !== id),
    { ...input, id, preferences: {} } as User,
  ];
  const roles = [
    ...ctx.userRoles.filter((r) => r.userId !== id),
    ...input.roles.map((role) => ({ userId: id, role })),
  ];
  if (activeAdmins(users, roles).length === 0)
    e.roles = "Debe existir al menos un administrador activo.";
  return e;
}

/** ¿Se puede desactivar o activar el usuario? */
export function activationError(
  userId: string,
  active: boolean,
  users: User[],
  userRoles: UserRole[],
): string | undefined {
  const next = users.map((u) => (u.id === userId ? { ...u, active } : u));
  if (activeAdmins(next, userRoles).length === 0)
    return "Debe existir al menos un administrador activo.";
  return undefined;
}
