import type { TeamInput, TeamRecord } from "./types";

export type TeamErrors = Partial<Record<keyof TeamInput, string>>;

const norm = (s: string) =>
  s
    .trim()
    .toLocaleLowerCase("es")
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "");

export function validateTeam(
  input: TeamInput,
  existing: TeamRecord[],
  editingId?: string,
): TeamErrors {
  const errors: TeamErrors = {};
  const name = input.name.trim();
  if (!name) errors.name = "El nombre del equipo es obligatorio.";
  else if (name.length < 3) errors.name = "El nombre debe tener al menos 3 caracteres.";
  else if (name.length > 40) errors.name = "El nombre no puede superar 40 caracteres.";
  else if (existing.some((t) => t.id !== editingId && norm(t.name) === norm(name)))
    errors.name = "Ya existe un equipo con ese nombre.";
  if (input.coach.length > 60) errors.coach = "Máximo 60 caracteres.";
  if (input.description.length > 300) errors.description = "Máximo 300 caracteres.";
  return errors;
}

export function shortCode(name: string) {
  const words = name
    .trim()
    .split(/\s+/)
    .filter((w) => !/^(fc|cd|club|de|del|la|el)$/i.test(w));
  const base = (
    words.length > 1 ? words.map((w) => w[0]).join("") : (words[0] ?? name)
  ).toUpperCase();
  return base
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .replace(/[^A-Z0-9]/g, "")
    .slice(0, 3)
    .padEnd(3, "X");
}
