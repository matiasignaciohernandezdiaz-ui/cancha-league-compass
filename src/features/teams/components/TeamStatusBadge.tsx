import { cn } from "@/lib/utils";
import type { TeamStatus } from "../types";
const map: Record<TeamStatus, { label: string; cls: string }> = {
  activo: { label: "Activo", cls: "bg-primary/15 text-primary" },
  inactivo: { label: "Inactivo", cls: "bg-muted text-muted-foreground" },
  suspendido: {
    label: "Suspendido",
    cls: "bg-destructive/20 text-[color-mix(in_oklch,var(--destructive)_65%,white)]",
  },
};
export const teamStatusOptions = Object.entries(map).map(([value, m]) => ({
  value: value as TeamStatus,
  label: m.label,
}));
export function TeamStatusBadge({ status }: { status: TeamStatus }) {
  const m = map[status];
  return (
    <span
      className={cn(
        "inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-full px-2.5 py-0.5 text-[11px] font-semibold",
        m.cls,
      )}
    >
      <span className="h-1.5 w-1.5 rounded-full bg-current" />
      {m.label}
    </span>
  );
}
