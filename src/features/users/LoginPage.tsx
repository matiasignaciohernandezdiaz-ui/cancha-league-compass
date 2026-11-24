import { useNavigate } from "@tanstack/react-router";
import { LogIn } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/common/PageHeader";
import { useLeague } from "@/features/league/store";
import { rolesOf } from "@/features/league/permissions";
import { RolePills, UserAvatar } from "./UserBits";

/**
 * Ingreso de DEMOSTRACIÓN: se elige un usuario activo, sin contraseña.
 * No es autenticación: la real (JWT + refresh en cookie HttpOnly) será del backend.
 */
export function LoginPage() {
  const { users, userRoles, currentUser, getTeam, login } = useLeague();
  const navigate = useNavigate();
  const active = users.filter((u) => u.active);

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Modo demostración"
        title="Ingresar"
        description="Elige un usuario de ejemplo. Sin contraseñas ni tokens: el acceso real lo gestionará el backend."
      />
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        {active.map((u) => {
          const current = u.id === currentUser?.id;
          const team = u.teamId ? getTeam(u.teamId) : undefined;
          return (
            <article
              key={u.id}
              className="group relative overflow-hidden rounded-2xl border border-border bg-card p-5 shadow-card transition-all hover:-translate-y-0.5 hover:border-primary/30"
            >
              <div className="flex items-start gap-4">
                <UserAvatar user={u} size="lg" />
                <div className="min-w-0 flex-1">
                  <h3 className="truncate text-xl font-bold uppercase">{u.name}</h3>
                  <p className="truncate text-sm text-muted-foreground">
                    {u.email}
                    {team ? ` · ${team.name}` : ""}
                  </p>
                  <div className="mt-2">
                    <RolePills roles={rolesOf(u.id, userRoles)} />
                  </div>
                </div>
              </div>
              <Button
                className="mt-4 w-full font-semibold"
                disabled={current}
                onClick={() => {
                  const res = login(u.id);
                  if (!res.ok) {
                    toast.error("No se pudo ingresar", { description: res.error });
                    return;
                  }
                  toast.success(`Ingresaste como ${u.name}`, { description: "Modo demostración" });
                  navigate({ to: "/" });
                }}
              >
                <LogIn /> {current ? "Sesión actual" : "Ingresar"}
              </Button>
            </article>
          );
        })}
      </div>
    </div>
  );
}
