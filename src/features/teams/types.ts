// Contrato del módulo Equipos. Mantener alineado con los DTO de la futura API ASP.NET Core.
export type TeamStatus = "activo" | "inactivo" | "suspendido";

export interface TeamRecord {
  id: string;
  name: string;
  short: string;
  coach: string;
  description: string;
  color: string; // color CSS (hex u oklch)
  crestUrl?: string | undefined; // imagen del escudo (data URL local; URL de la API en el futuro)
  status: TeamStatus;
  createdAt: string; // ISO yyyy-mm-dd
}

export type TeamInput = Omit<TeamRecord, "id" | "createdAt" | "short">;

export interface RosterPlayer {
  id: string;
  name: string;
  position: "POR" | "DEF" | "MED" | "DEL";
  number: number;
  goals: number;
}
export interface TeamRecordStats {
  pj: number;
  g: number;
  e: number;
  p: number;
  gf: number;
  gc: number;
}
