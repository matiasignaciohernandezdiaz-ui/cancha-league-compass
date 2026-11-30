import { useMemo, useState } from "react";
import { Plus, Search, UserX } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { PageHeader } from "@/components/common/PageHeader";
import { AccessDenied } from "@/components/common/AccessDenied";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { useLeague } from "@/features/league/store";
import { allRoles, roleLabel, rolesOf } from "@/features/league/permissions";
import { norm } from "@/features/league/validation";
import type { Role, User } from "@/features/league/types";
import { useAuth } from "@/features/auth/auth-state";
import { useCan } from "@/features/auth/useCan";
import { RolePills, UserAvatar, UserStatusPill } from "./UserBits";
import { UserFormDialog } from "./UserFormDialog";

/** Administración de usuarios (solo administradores). Los usuarios se desactivan, no se eliminan. */
export function UsersPage() {
  const { users, userRoles, getTeam, currentUser, setUserActive } = useLeague();
  const demo = useAuth().mode === "demo";
  const canDo = useCan();
  const [q, setQ] = useState("");
  const [role, setRole] = useState<Role | "todos">("todos");
  const [status, setStatus] = useState<"todos" | "activos" | "inactivos">("todos");
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<User | undefined>();
  const [toggling, setToggling] = useState<User | null>(null);

  const filtered = useMemo(() => {
    const text = norm(q);
    return users
      .filter(
        (u) =>
          (!text || norm(`${u.name} ${u.email}`).includes(text)) &&
          (role === "todos" || rolesOf(u.id, userRoles).includes(role)) &&
          (status === "todos" || (status === "activos") === u.active),
      )
      .sort((a, b) => Number(b.active) - Number(a.active) || a.name.localeCompare(b.name, "es"));
  }, [users, userRoles, q, role, status]);

  if (!demo) return <AccessDenied message="La administración de usuarios no está disponible." />;
  if (!canDo("users.manage"))
    return <AccessDenied message="Solo los administradores gestionan usuarios." showLogin />;

  const confirmToggle = () => {
    if (!toggling) return;
    const res = setUserActive(toggling.id, !toggling.active);
    if (res.ok)
      toast.success(toggling.active ? "Usuario desactivado" : "Usuario activado", {
        description: toggling.name,
      });
    else toast.error("No se pudo cambiar el estado", { description: res.error });
  };

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Administración"
        title="Usuarios"
        description={`${users.filter((u) => u.active).length} activos de ${users.length} · Modo demostración (sin contraseñas).`}
        actions={
          <Button
            onClick={() => {
              setEditing(undefined);
              setFormOpen(true);
            }}
            className="rounded-xl font-bold shadow-glow"
          >
            <Plus /> Crear usuario
          </Button>
        }
      />

      <div className="mb-5 flex flex-col gap-3 rounded-2xl border border-border bg-card p-3 xl:flex-row xl:items-center">
        <div className="relative flex-1">
          <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={q}
            onChange={(e) => setQ(e.target.value)}
            placeholder="Buscar por nombre o correo…"
            className="pl-9"
            aria-label="Buscar usuario"
          />
        </div>
        <div className="grid grid-cols-1 gap-2 sm:grid-cols-2 xl:flex">
          <Select value={role} onValueChange={(v) => setRole(v as Role | "todos")}>
            <SelectTrigger className="w-full xl:w-48" aria-label="Filtrar por rol">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="todos">Todos los roles</SelectItem>
              {allRoles.map((r) => (
                <SelectItem key={r} value={r}>
                  {roleLabel[r]}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          <Select value={status} onValueChange={(v) => setStatus(v as typeof status)}>
            <SelectTrigger className="w-full xl:w-40" aria-label="Filtrar por estado">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value="todos">Todos los estados</SelectItem>
              <SelectItem value="activos">Activos</SelectItem>
              <SelectItem value="inactivos">Inactivos</SelectItem>
            </SelectContent>
          </Select>
        </div>
      </div>

      {filtered.length === 0 ? (
        <div className="pitch-lines flex flex-col items-center rounded-2xl border border-dashed border-border bg-card py-16 text-center">
          <UserX className="h-12 w-12 text-muted-foreground" />
          <h2 className="mt-4 text-2xl font-bold uppercase">Sin resultados</h2>
          <p className="mt-1 text-sm text-muted-foreground">Prueba con otra búsqueda o filtros.</p>
          <Button
            variant="outline"
            className="mt-5"
            onClick={() => {
              setQ("");
              setRole("todos");
              setStatus("todos");
            }}
          >
            Limpiar filtros
          </Button>
        </div>
      ) : (
        <div className="overflow-x-auto rounded-2xl border border-border bg-card">
          <table className="w-full text-sm">
            <thead className="text-left text-xs uppercase tracking-wider text-muted-foreground">
              <tr className="border-b border-border">
                <th className="p-4">Usuario</th>
                <th className="p-4">Roles</th>
                <th className="p-4">Equipo</th>
                <th className="p-4">Estado</th>
                <th className="p-4 text-right">Acciones</th>
              </tr>
            </thead>
            <tbody>
              {filtered.map((u) => (
                <tr key={u.id} className="border-b border-border last:border-0 hover:bg-surface/40">
                  <td className="p-4">
                    <div className="flex items-center gap-3">
                      <UserAvatar user={u} size="sm" />
                      <div className="min-w-0">
                        <p className="truncate font-semibold">
                          {u.name}
                          {u.id === currentUser?.id && (
                            <span className="ml-1 text-xs font-normal text-muted-foreground">
                              (tú)
                            </span>
                          )}
                        </p>
                        <p className="truncate text-xs text-muted-foreground">{u.email}</p>
                      </div>
                    </div>
                  </td>
                  <td className="p-4">
                    <RolePills roles={rolesOf(u.id, userRoles)} />
                  </td>
                  <td className="p-4 text-muted-foreground">
                    {u.teamId ? (getTeam(u.teamId)?.name ?? "—") : "—"}
                  </td>
                  <td className="p-4">
                    <UserStatusPill active={u.active} />
                  </td>
                  <td className="p-4">
                    <div className="flex justify-end gap-1">
                      <Button
                        size="sm"
                        variant="ghost"
                        onClick={() => {
                          setEditing(u);
                          setFormOpen(true);
                        }}
                      >
                        Editar
                      </Button>
                      <Button
                        size="sm"
                        variant="ghost"
                        className={u.active ? "text-destructive hover:text-destructive" : ""}
                        onClick={() => setToggling(u)}
                      >
                        {u.active ? "Desactivar" : "Activar"}
                      </Button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <UserFormDialog open={formOpen} onOpenChange={setFormOpen} user={editing} />
      <ConfirmDialog
        open={!!toggling}
        onOpenChange={(o) => !o && setToggling(null)}
        title={`¿${toggling?.active ? "Desactivar" : "Activar"} a ${toggling?.name ?? ""}?`}
        description={
          toggling?.active
            ? "No podrá ingresar mientras esté inactivo. Su historial se conserva."
            : "Podrá volver a ingresar con sus roles actuales."
        }
        confirmLabel={toggling?.active ? "Desactivar" : "Activar"}
        onConfirm={confirmToggle}
      />
    </div>
  );
}
