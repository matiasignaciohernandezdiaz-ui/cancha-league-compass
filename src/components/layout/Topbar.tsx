import { useState } from "react";
import { SidebarTrigger } from "@/components/ui/sidebar";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { GlobalSearch } from "./GlobalSearch";
import { NotificationsMenu } from "./NotificationsMenu";
import { useCan } from "@/features/auth/useCan";
import { Avatar, AvatarFallback, AvatarImage } from "@/components/ui/avatar";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Link, useNavigate } from "@tanstack/react-router";
import { toast } from "sonner";
import { Pill } from "@/components/common/Pill";
import { useLeague } from "@/features/league/store";
import { roleLabel } from "@/features/league/permissions";
import { useAuth } from "@/features/auth/auth-state";

const initials = (name: string) =>
  name
    .split(/\s+/)
    .map((w) => w[0] ?? "")
    .join("")
    .slice(0, 2)
    .toUpperCase();

export function Topbar() {
  const { currentUser, actor, logout, resetDemo } = useLeague();
  const demo = useAuth().mode === "demo";
  const [confirmReset, setConfirmReset] = useState(false);
  const canDo = useCan();
  const navigate = useNavigate();
  const name = currentUser?.name ?? "Visitante";
  const roles = currentUser ? actor.roles.map((r) => roleLabel[r]).join(" · ") : "Sin sesión";

  return (
    <header className="sticky top-0 z-20 flex h-16 items-center gap-3 border-b border-border bg-background/80 px-4 backdrop-blur-xl md:px-6">
      <SidebarTrigger className="text-muted-foreground hover:text-foreground" />
      <GlobalSearch />
      <div className="ml-auto flex items-center gap-2">
        {demo && (
          <span title="Sesión simulada: sin contraseñas ni tokens. Los datos se guardan solo en este navegador. La seguridad real la aplicará el backend.">
            <Pill tone="warning">Modo demostración</Pill>
          </span>
        )}
        {demo && <NotificationsMenu />}
        <DropdownMenu>
          <DropdownMenuTrigger className="flex items-center gap-2.5 rounded-xl bg-card py-1.5 pl-1.5 pr-3 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
            <Avatar className="h-7 w-7">
              {currentUser?.photoUrl && <AvatarImage src={currentUser.photoUrl} alt={name} />}
              <AvatarFallback className="bg-secondary text-xs font-bold text-secondary-foreground">
                {initials(name)}
              </AvatarFallback>
            </Avatar>
            <div className="hidden text-left leading-tight md:block">
              <p className="text-sm font-semibold">{name}</p>
              <p className="text-[11px] text-muted-foreground">{roles}</p>
            </div>
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end" className="w-48">
            <DropdownMenuLabel>Mi cuenta</DropdownMenuLabel>
            <DropdownMenuSeparator />
            {demo && currentUser && (
              <>
                <DropdownMenuItem asChild>
                  <Link to="/perfil">Perfil de usuario</Link>
                </DropdownMenuItem>
                <DropdownMenuItem asChild>
                  <Link to="/perfil">Preferencias</Link>
                </DropdownMenuItem>
              </>
            )}
            {(demo || !currentUser) && (
              <DropdownMenuItem asChild>
                <Link to="/ingresar">{currentUser ? "Cambiar de usuario" : "Ingresar"}</Link>
              </DropdownMenuItem>
            )}
            {demo && canDo("demo.reset") && (
              <DropdownMenuItem onSelect={() => setConfirmReset(true)}>
                Restablecer datos de demostración
              </DropdownMenuItem>
            )}
            {currentUser && (
              <>
                <DropdownMenuSeparator />
                <DropdownMenuItem
                  className="text-destructive"
                  onSelect={() => {
                    // En modo api se cierra en el servidor; el token local se olvida aunque falle la red.
                    void Promise.resolve(logout())
                      .catch(() => undefined)
                      .finally(() => {
                        toast.success("Sesión cerrada", { description: "Navegas como visitante." });
                        void navigate({ to: "/" });
                      });
                  }}
                >
                  Cerrar sesión
                </DropdownMenuItem>
              </>
            )}
          </DropdownMenuContent>
        </DropdownMenu>
      </div>
      <ConfirmDialog
        open={confirmReset}
        onOpenChange={setConfirmReset}
        title="¿Restablecer los datos de demostración?"
        description="Se borrarán todos los cambios guardados en este navegador (equipos, jugadores, torneos, partidos, disciplina, usuarios y notificaciones leídas) y se volverá a los datos iniciales."
        confirmLabel="Restablecer"
        onConfirm={() => {
          const res = resetDemo();
          if (!res.ok) {
            toast.error("No se pudo restablecer", { description: res.error });
            return;
          }
          toast.success("Datos de demostración restablecidos", {
            description: "Se volvió a los datos iniciales.",
          });
          navigate({ to: "/" });
        }}
      />
    </header>
  );
}
