import type { LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";
export function StatCard({
  label,
  value,
  delta,
  icon: Icon,
  tone = "primary",
}: {
  label: string;
  value: string | number;
  delta?: string;
  icon: LucideIcon;
  tone?: "primary" | "secondary";
}) {
  return (
    <div className="group relative overflow-hidden rounded-2xl border border-border bg-card p-5 shadow-card transition-transform hover:-translate-y-0.5">
      <div
        className={cn(
          "absolute -right-8 -top-8 h-28 w-28 rounded-full blur-2xl opacity-25",
          tone === "primary" ? "bg-primary" : "bg-secondary",
        )}
      />
      <div className="relative flex items-start justify-between">
        <p className="text-sm text-muted-foreground">{label}</p>
        <div
          className={cn(
            "grid h-10 w-10 place-items-center rounded-xl",
            tone === "primary" ? "bg-primary/15 text-primary" : "bg-secondary/20 text-secondary",
          )}
        >
          <Icon className="h-5 w-5" />
        </div>
      </div>
      <p className="relative mt-3 font-display text-4xl font-extrabold">{value}</p>
      {delta && <p className="relative mt-1 text-xs text-primary">{delta}</p>}
    </div>
  );
}
