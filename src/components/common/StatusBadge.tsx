import type { MatchStatus } from "@/features/league/types";
import { cn } from "@/lib/utils";
const map: Record<MatchStatus, { label: string; cls: string }> = {
  // Mismo tono que el resto de píldoras, aclarado para contraste AA (ver Pill.tsx).
  programado: {
    label: "Programado",
    cls: "bg-secondary/20 text-[color-mix(in_oklch,var(--secondary)_50%,white)]",
  },
  "en-vivo": {
    label: "En juego",
    cls: "bg-destructive/20 text-[color-mix(in_oklch,var(--destructive)_65%,white)]",
  },
  descanso: { label: "Descanso", cls: "bg-warning/15 text-warning" },
  finalizado: { label: "Finalizado", cls: "bg-primary/15 text-primary" },
  suspendido: { label: "Suspendido", cls: "bg-warning/15 text-warning" },
  cancelado: { label: "Cancelado", cls: "bg-muted text-muted-foreground" },
};
export function StatusBadge({ status }: { status: MatchStatus }) {
  const m = map[status];
  return (
    <span
      className={cn(
        "inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-full px-2.5 py-0.5 text-[11px] font-semibold",
        m.cls,
      )}
    >
      {status === "en-vivo" && (
        <span className="h-1.5 w-1.5 animate-pulse rounded-full bg-destructive" />
      )}
      {m.label}
    </span>
  );
}
