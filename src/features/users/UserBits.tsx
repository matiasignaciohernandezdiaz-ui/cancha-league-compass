import { TeamCrest } from "@/components/common/TeamCrest";
import { Pill } from "@/components/common/Pill";
import { roleLabel } from "@/features/league/permissions";
import type { Role, User } from "@/features/league/types";

const initials = (name: string) =>
  name
    .split(/\s+/)
    .map((w) => w[0] ?? "")
    .join("")
    .slice(0, 2)
    .toUpperCase() || "U";

/** Avatar del usuario con el estilo del escudo (foto o iniciales). */
export function UserAvatar({
  user,
  size = "md",
}: {
  user: Pick<User, "name" | "photoUrl">;
  size?: "sm" | "md" | "lg" | "xl";
}) {
  return (
    <TeamCrest
      size={size}
      team={{
        short: initials(user.name),
        color: "var(--secondary)",
        crestUrl: user.photoUrl,
        name: user.name,
      }}
    />
  );
}

const roleTone: Record<Role, "primary" | "secondary" | "muted" | "warning"> = {
  admin: "primary",
  organizador: "secondary",
  delegado: "warning",
  arbitro: "secondary",
  publico: "muted",
};

export function RolePills({ roles }: { roles: Role[] }) {
  return (
    <div className="flex flex-wrap gap-1">
      {roles.map((r) => (
        <Pill key={r} tone={roleTone[r]} dot={false}>
          {roleLabel[r]}
        </Pill>
      ))}
    </div>
  );
}

export function UserStatusPill({ active }: { active: boolean }) {
  return <Pill tone={active ? "primary" : "muted"}>{active ? "Activo" : "Inactivo"}</Pill>;
}
