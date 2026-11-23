import { ageOn } from "@/features/league/validation";

const todayIso = () => new Date().toISOString().slice(0, 10);

/** Edad como texto ("—" si no hay fecha válida). */
export function ageLabel(birthDate: string) {
  if (!birthDate) return "—";
  const age = ageOn(birthDate, todayIso());
  return Number.isNaN(age) ? "—" : `${age} años`;
}
