import { useEffect, useState } from "react";
import { ImagePlus, X } from "lucide-react";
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
import { Panel } from "@/components/common/Panel";
import { FormField } from "@/components/common/FormField";
import { AccessDenied } from "@/components/common/AccessDenied";
import { useLeague } from "@/features/league/store";
import { useAuth } from "@/features/auth/auth-state";
import { useVisibleTournaments } from "@/features/auth/useCan";
import { RolePills, UserAvatar, UserStatusPill } from "./UserBits";

const NONE = "__none__";

/** Perfil propio: nombre visible, foto y preferencias. Roles, estado, equipo y correo los gestiona un administrador. */
export function ProfilePage() {
  const demo = useAuth().mode === "demo";
  const { currentUser, actor, getTeam, updateProfile } = useLeague();
  const tournaments = useVisibleTournaments();
  const [name, setName] = useState("");
  const [photoUrl, setPhotoUrl] = useState<string | undefined>();
  const [defaultTournamentId, setDefault] = useState<string | undefined>();
  const [error, setError] = useState<string | undefined>();
  useEffect(() => {
    setName(currentUser?.name ?? "");
    setPhotoUrl(currentUser?.photoUrl);
    setDefault(currentUser?.preferences.defaultTournamentId);
    setError(undefined);
  }, [currentUser]);

  if (!demo) return <AccessDenied message="La edición del perfil no está disponible." />;
  if (!currentUser)
    return <AccessDenied message="Ingresa con un usuario para ver tu perfil." showLogin />;

  const onFile = (file?: File) => {
    if (!file) return;
    if (!file.type.startsWith("image/")) return void toast.error("El archivo debe ser una imagen.");
    if (file.size > 1024 * 1024) return void toast.error("La imagen no puede superar 1 MB.");
    const reader = new FileReader();
    reader.onload = () => setPhotoUrl(String(reader.result));
    reader.readAsDataURL(file);
  };
  const save = (e: React.FormEvent) => {
    e.preventDefault();
    const res = updateProfile({ name, photoUrl, preferences: { defaultTournamentId } });
    if (!res.ok) {
      setError(res.errors.name);
      toast.error("Revisa los campos marcados.");
      return;
    }
    setError(undefined);
    toast.success("Perfil actualizado");
  };
  const team = currentUser.teamId ? getTeam(currentUser.teamId) : undefined;

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader eyebrow="Mi cuenta" title="Perfil de usuario" description="Modo demostración." />
      <div className="grid gap-6 lg:grid-cols-3">
        <Panel title="Cuenta">
          <div className="flex items-center gap-4">
            <UserAvatar user={{ name, photoUrl }} size="xl" />
            <div className="min-w-0">
              <p className="truncate text-lg font-bold uppercase">{currentUser.name}</p>
              <UserStatusPill active={currentUser.active} />
            </div>
          </div>
          <dl className="mt-4 space-y-2 text-sm">
            <div className="flex items-center justify-between gap-3 border-b border-border pb-2">
              <dt className="text-muted-foreground">Correo</dt>
              <dd className="truncate font-semibold">{currentUser.email}</dd>
            </div>
            <div className="flex items-center justify-between gap-3 border-b border-border pb-2">
              <dt className="text-muted-foreground">Roles</dt>
              <dd>
                <RolePills roles={actor.roles} />
              </dd>
            </div>
            <div className="flex items-center justify-between gap-3 pb-2">
              <dt className="text-muted-foreground">Equipo</dt>
              <dd className="font-semibold">{team?.name ?? "—"}</dd>
            </div>
          </dl>
          <p className="mt-3 text-xs text-muted-foreground">
            El correo, los roles, el equipo y el estado los gestiona un administrador.
          </p>
        </Panel>
        <Panel title="Editar perfil" className="lg:col-span-2">
          <form onSubmit={save} className="space-y-4" noValidate>
            <div className="flex flex-wrap items-center gap-2 rounded-xl border border-border bg-surface/50 p-3">
              <Button
                type="button"
                variant="outline"
                size="sm"
                asChild
                className="cursor-pointer border-border"
              >
                <label>
                  <ImagePlus /> Subir foto
                  <input
                    type="file"
                    accept="image/*"
                    className="sr-only"
                    onChange={(e) => onFile(e.target.files?.[0])}
                  />
                </label>
              </Button>
              {photoUrl && (
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  onClick={() => setPhotoUrl(undefined)}
                >
                  <X /> Quitar
                </Button>
              )}
            </div>
            <FormField label="Nombre visible *" error={error} htmlFor="p-name">
              <Input
                id="p-name"
                value={name}
                onChange={(e) => {
                  setName(e.target.value);
                  setError(undefined);
                }}
                aria-invalid={!!error}
              />
            </FormField>
            <FormField label="Torneo predeterminado" htmlFor="p-tour">
              <Select
                value={defaultTournamentId ?? NONE}
                onValueChange={(v) => setDefault(v === NONE ? undefined : v)}
              >
                <SelectTrigger id="p-tour">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={NONE}>Automático (liga en curso)</SelectItem>
                  {tournaments.map((t) => (
                    <SelectItem key={t.id} value={t.id}>
                      {t.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FormField>
            <p className="text-xs text-muted-foreground">
              El torneo predeterminado se muestra al abrir Clasificación y Estadísticas.
            </p>
            <div className="flex justify-end">
              <Button type="submit" className="font-bold">
                Guardar cambios
              </Button>
            </div>
          </form>
        </Panel>
      </div>
    </div>
  );
}
