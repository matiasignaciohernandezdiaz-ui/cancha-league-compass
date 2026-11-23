import type { MatchStatus } from "@/features/league/types";
import { cn } from "@/lib/utils";
const map: Record<MatchStatus, { label: string; cls: string }> = {
  programado: { label: "Programado", cls: "bg-secondary/20 text-secondary" },
  "en-vivo": { label: "En vivo", cls: "bg-destructive/20 text-destructive" },
  finalizado: { label: "Finalizado", cls: "bg-primary/15 text-primary" },
  suspendido: { label: "Suspendido", cls: "bg-warning/15 text-warning" },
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
