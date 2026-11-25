import { cn } from "@/lib/utils";
export type PillTone = "primary" | "secondary" | "muted" | "danger" | "warning";
const tones: Record<PillTone, string> = {
  primary: "bg-primary/15 text-primary",
  // Texto del mismo tono, aclarado para cumplir contraste AA (≥4.5:1) sobre su fondo.
  secondary: "bg-secondary/20 text-[color-mix(in_oklch,var(--secondary)_50%,white)]",
  muted: "bg-muted text-muted-foreground",
  danger: "bg-destructive/20 text-[color-mix(in_oklch,var(--destructive)_65%,white)]",
  warning: "bg-warning/15 text-warning",
};
export function Pill({
  tone,
  children,
  dot = true,
}: {
  tone: PillTone;
  children: React.ReactNode;
  dot?: boolean;
}) {
  return (
    <span
      className={cn(
        "inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-full px-2.5 py-0.5 text-[11px] font-semibold",
        tones[tone],
      )}
    >
      {dot && <span className="h-1.5 w-1.5 rounded-full bg-current" />}
      {children}
    </span>
  );
}
