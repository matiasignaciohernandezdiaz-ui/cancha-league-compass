import type { Team } from "@/data/mock";
import { cn } from "@/lib/utils";
export function TeamCrest({ team, size = "md" }: { team: Team; size?: "sm" | "md" | "lg" }) {
  const s = { sm: "h-7 w-7 text-[10px]", md: "h-10 w-10 text-xs", lg: "h-14 w-14 text-sm" }[size];
  return (
    <div className={cn("grid shrink-0 place-items-center rounded-xl border border-border font-display font-extrabold text-primary-foreground", s)}
      style={{ background: `linear-gradient(145deg, ${team.color}, color-mix(in oklab, ${team.color} 45%, var(--background)))` }}>
      {team.short}
    </div>
  );
}
