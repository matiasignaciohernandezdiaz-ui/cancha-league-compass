import {
  LayoutDashboard,
  Shield,
  Users,
  Trophy,
  CalendarDays,
  ListOrdered,
  BarChart3,
  ShieldAlert,
  UserCog,
  type LucideIcon,
} from "lucide-react";
import type { Action } from "@/features/league/permissions";

export interface NavItem {
  title: string;
  to:
    | "/"
    | "/equipos"
    | "/jugadores"
    | "/torneos"
    | "/partidos"
    | "/clasificacion"
    | "/estadisticas"
    | "/disciplina"
    | "/usuarios";
  icon: LucideIcon;
  /** Permiso necesario para mostrar el ítem (solo experiencia de uso). */
  permission?: Action;
  /** Módulo sin escrituras reales todavía: solo se ofrece en modo demo. */
  demoOnly?: boolean;
}

export const navGroups: { label: string; items: NavItem[] }[] = [
  { label: "General", items: [{ title: "Panel principal", to: "/", icon: LayoutDashboard }] },
  {
    label: "Liga",
    items: [
      { title: "Equipos", to: "/equipos", icon: Shield },
      { title: "Jugadores", to: "/jugadores", icon: Users },
      { title: "Torneos", to: "/torneos", icon: Trophy },
      { title: "Partidos", to: "/partidos", icon: CalendarDays },
    ],
  },
  {
    label: "Competición",
    items: [
      { title: "Clasificación", to: "/clasificacion", icon: ListOrdered },
      { title: "Estadísticas", to: "/estadisticas", icon: BarChart3 },
      { title: "Disciplina", to: "/disciplina", icon: ShieldAlert, demoOnly: true },
    ],
  },
  {
    label: "Administración",
    items: [
      {
        title: "Usuarios",
        to: "/usuarios",
        icon: UserCog,
        permission: "users.manage",
        demoOnly: true,
      },
    ],
  },
];
