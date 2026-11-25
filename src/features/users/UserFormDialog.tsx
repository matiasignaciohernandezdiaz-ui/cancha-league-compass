import { useEffect, useState } from "react";
import { toast } from "sonner";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { FormField } from "@/components/common/FormField";
import { useLeague } from "@/features/league/store";
import { allRoles, roleLabel, rolesOf } from "@/features/league/permissions";
import type { UserErrors, UserInput } from "@/features/league/user-rules";
import type { User } from "@/features/league/types";
import { withoutError } from "@/features/league/validation";

const NONE = "__none__";
const blank = (): UserInput => ({
  name: "",
  email: "",
  active: true,
  roles: ["publico"],
  teamId: undefined,
});

/** Crear o editar un usuario (solo administradores): nombre, correo, roles y equipo del delegado. */
export function UserFormDialog({
  open,
  onOpenChange,
  user,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  user?: User | undefined;
}) {
  const { teams, userRoles, saveUser } = useLeague();
  const [form, setForm] = useState<UserInput>(blank);
  const [errors, setErrors] = useState<UserErrors>({});
  useEffect(() => {
    if (!open) return;
    setErrors({});
    setForm(
      user
        ? {
            name: user.name,
            email: user.email,
            photoUrl: user.photoUrl,
            active: user.active,
            teamId: user.teamId,
            roles: rolesOf(user.id, userRoles),
          }
        : blank(),
    );
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, user]);

  const toggleRole = (r: (typeof allRoles)[number], on: boolean) => {
    setForm((f) => ({ ...f, roles: on ? [...f.roles, r] : f.roles.filter((x) => x !== r) }));
    setErrors((e) => withoutError(withoutError(e, "roles"), "teamId"));
  };

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    const res = saveUser(form, user?.id);
    if (!res.ok) {
      setErrors(res.errors);
      toast.error("Revisa los campos marcados.");
      return;
    }
    toast.success(user ? "Usuario actualizado" : "Usuario creado", { description: res.item.name });
    onOpenChange(false);
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[92vh] overflow-y-auto border-border bg-card sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="font-display text-2xl uppercase">
            {user ? "Editar usuario" : "Crear usuario"}
          </DialogTitle>
          <DialogDescription>
            Modo demostración: sin contraseñas. El acceso real lo gestionará el backend.
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <FormField label="Nombre *" error={errors.name} htmlFor="u-name">
            <Input
              id="u-name"
              value={form.name}
              onChange={(e) => {
                setForm((f) => ({ ...f, name: e.target.value }));
                setErrors((er) => withoutError(er, "name"));
              }}
              aria-invalid={!!errors.name}
            />
          </FormField>
          <FormField label="Correo *" error={errors.email} htmlFor="u-email">
            <Input
              id="u-email"
              type="email"
              value={form.email}
              onChange={(e) => {
                setForm((f) => ({ ...f, email: e.target.value }));
                setErrors((er) => withoutError(er, "email"));
              }}
              placeholder="nombre@ejemplo.cl"
              aria-invalid={!!errors.email}
            />
          </FormField>
          <FormField label="Roles *" error={errors.roles}>
            <div className="grid gap-1 rounded-xl border border-border bg-surface/50 p-2 sm:grid-cols-2">
              {allRoles.map((r) => {
                const id = `u-role-${r}`;
                return (
                  <label
                    key={r}
                    htmlFor={id}
                    className="flex cursor-pointer items-center gap-2.5 rounded-lg p-2 hover:bg-surface"
                  >
                    <Checkbox
                      id={id}
                      checked={form.roles.includes(r)}
                      onCheckedChange={(c) => toggleRole(r, c === true)}
                    />
                    <span className="text-sm font-medium">{roleLabel[r]}</span>
                  </label>
                );
              })}
            </div>
          </FormField>
          {form.roles.includes("delegado") && (
            <FormField label="Equipo del delegado *" error={errors.teamId} htmlFor="u-team">
              <Select
                value={form.teamId ?? NONE}
                onValueChange={(v) => {
                  setForm((f) => ({ ...f, teamId: v === NONE ? undefined : v }));
                  setErrors((er) => withoutError(er, "teamId"));
                }}
              >
                <SelectTrigger id="u-team" aria-invalid={!!errors.teamId}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={NONE}>Sin equipo</SelectItem>
                  {teams.map((t) => (
                    <SelectItem key={t.id} value={t.id}>
                      {t.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FormField>
          )}
          <DialogFooter className="gap-2">
            <Button type="button" variant="ghost" onClick={() => onOpenChange(false)}>
              Cancelar
            </Button>
            <Button type="submit" className="font-bold">
              {user ? "Guardar cambios" : "Crear usuario"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
