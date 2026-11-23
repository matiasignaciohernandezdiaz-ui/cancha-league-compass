import { cn } from "@/lib/utils";
interface CrestTeam {
  short: string;
  color: string;
  crestUrl?: string | undefined;
  name?: string | undefined;
}
export function TeamCrest({
  team,
  size = "md",
}: {
  team: CrestTeam;
  size?: "sm" | "md" | "lg" | "xl";
}) {
  const s = {
    sm: "h-7 w-7 text-[10px]",
    md: "h-10 w-10 text-xs",
    lg: "h-14 w-14 text-sm",
    xl: "h-24 w-24 text-2xl rounded-2xl",
  }[size];
  if (team.crestUrl)
    return (
      <img
        src={team.crestUrl}
        alt={team.name ? `Escudo de ${team.name}` : "Escudo"}
        className={cn("shrink-0 rounded-xl border border-border bg-surface object-cover", s)}
      />
    );
  return (
    <div
      className={cn(
        "grid shrink-0 place-items-center rounded-xl border border-border font-display font-extrabold text-primary-foreground",
        s,
      )}
      style={{
        background: `linear-gradient(145deg, ${team.color}, color-mix(in oklab, ${team.color} 45%, var(--background)))`,
      }}
    >
      {team.short}
    </div>
  );
}
