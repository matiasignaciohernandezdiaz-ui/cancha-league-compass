import { useEffect, useState } from "react";
import { ImagePlus, X } from "lucide-react";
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
import { useActions } from "@/features/league/actions";
import { options, playerStatus } from "@/features/league/labels";
import { positionLabel, type Errors, type Player, type Position } from "@/features/league/types";
import { PlayerAvatar } from "./PlayerBits";
import { useCan } from "@/features/auth/useCan";
import { withoutError } from "@/features/league/validation";

type PlayerForm = Omit<Player, "id" | "number"> & { number: string };

const empty = (teamId: string): PlayerForm => ({
  firstName: "",
  lastName: "",
  teamId,
  position: "MED",
  number: "",
  birthDate: "",
  nationality: "Chile",
  status: "activo",
});
const positions = Object.keys(positionLabel) as Position[];

export function PlayerFormDialog({
  open,
  onOpenChange,
  player,
  defaultTeamId,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  player?: Player | undefined;
  defaultTeamId?: string | undefined;
}) {
  const { teams: allTeams, getTeam } = useLeague();
  const { savePlayer } = useActions();
  const canDo = useCan();
  // Solo los equipos a los que el usuario puede asignar jugadores (p. ej. el delegado, el suyo).
  const teams = allTeams.filter((t) =>
    player
      ? canDo("player.edit", { teamId: player.teamId, targetTeamId: t.id })
      : canDo("player.create", { teamId: t.id }),
  );
  const [form, setForm] = useState<PlayerForm>(empty(""));
  const [errors, setErrors] = useState<Errors<Player>>({});

  useEffect(() => {
    if (!open) return;
    setErrors({});
    if (player) {
      const { id: _id, number, ...rest } = player;
      setForm({ ...rest, number: String(number) });
    } else setForm(empty(defaultTeamId ?? ""));
  }, [open, player, defaultTeamId]);

  const set = <K extends keyof PlayerForm>(k: K, v: PlayerForm[K]) => {
    setForm((f) => ({ ...f, [k]: v }));
    setErrors((e) => withoutError(e, k));
  };

  const onFile = (file?: File) => {
    if (!file) return;
    if (!file.type.startsWith("image/")) {
      toast.error("El archivo debe ser una imagen.");
      return;
    }
    if (file.size > 1024 * 1024) {
      toast.error("La imagen no puede superar 1 MB.");
      return;
    }
    const reader = new FileReader();
    reader.onload = () => set("photoUrl", String(reader.result));
    reader.readAsDataURL(file);
  };

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    const input: Omit<Player, "id"> = {
      ...form,
      number: form.number.trim() === "" ? NaN : Number(form.number),
      nationality: form.nationality.trim(),
    };
    const res = await savePlayer(input, player?.id);
    if (!res.ok) {
      setErrors(res.errors);
      toast.error(res.message ?? "Revisa los campos marcados.");
      return;
    }
    const moved = player && player.teamId !== res.item.teamId;
    toast.success(player ? "Jugador actualizado" : "Jugador registrado", {
      description: moved
        ? `${res.item.firstName} ${res.item.lastName} ahora juega en ${getTeam(res.item.teamId)?.name}`
        : `${res.item.firstName} ${res.item.lastName}`,
    });
    onOpenChange(false);
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[92vh] overflow-y-auto border-border bg-card sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="font-display text-2xl uppercase">
            {player ? "Editar jugador" : "Registrar jugador"}
          </DialogTitle>
          <DialogDescription>Los campos marcados con * son obligatorios.</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <div className="flex items-center gap-4 rounded-xl border border-border bg-surface/50 p-3">
            <PlayerAvatar player={form} team={getTeam(form.teamId)} size="lg" />
            <div className="flex flex-wrap gap-2">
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
              {form.photoUrl && (
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  onClick={() => set("photoUrl", undefined)}
                >
                  <X /> Quitar
                </Button>
              )}
            </div>
          </div>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Nombre *" error={errors.firstName} htmlFor="pfirst">
              <Input
                id="pfirst"
                value={form.firstName}
                onChange={(e) => set("firstName", e.target.value)}
                placeholder="Ej: Matías"
                aria-invalid={!!errors.firstName}
              />
            </FormField>
            <FormField label="Apellido *" error={errors.lastName} htmlFor="plast">
              <Input
                id="plast"
                value={form.lastName}
                onChange={(e) => set("lastName", e.target.value)}
                placeholder="Ej: Leiva"
                aria-invalid={!!errors.lastName}
              />
            </FormField>
          </div>

          <FormField label="Equipo *" error={errors.teamId} htmlFor="pteam">
            <Select value={form.teamId} onValueChange={(v) => set("teamId", v)}>
              <SelectTrigger id="pteam" aria-invalid={!!errors.teamId}>
                <SelectValue placeholder="Selecciona un equipo" />
              </SelectTrigger>
              <SelectContent>
                {teams.map((t) => (
                  <SelectItem key={t.id} value={t.id}>
                    {t.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FormField>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Dorsal *" error={errors.number} htmlFor="pnum">
              <Input
                id="pnum"
                type="number"
                inputMode="numeric"
                min={1}
                max={99}
                value={form.number}
                onChange={(e) => set("number", e.target.value)}
                placeholder="1 – 99"
                aria-invalid={!!errors.number}
              />
            </FormField>
            <FormField label="Posición *" htmlFor="ppos">
              <Select value={form.position} onValueChange={(v) => set("position", v as Position)}>
                <SelectTrigger id="ppos">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {positions.map((p) => (
                    <SelectItem key={p} value={p}>
                      {positionLabel[p]}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FormField>
          </div>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Fecha de nacimiento" error={errors.birthDate} htmlFor="pbirth">
              <Input
                id="pbirth"
                type="date"
                value={form.birthDate}
                onChange={(e) => set("birthDate", e.target.value)}
                aria-invalid={!!errors.birthDate}
              />
            </FormField>
            <FormField label="Nacionalidad" error={errors.nationality} htmlFor="pnat">
              <Input
                id="pnat"
                value={form.nationality}
                onChange={(e) => set("nationality", e.target.value)}
                placeholder="Ej: Chile"
                aria-invalid={!!errors.nationality}
              />
            </FormField>
          </div>

          <FormField label="Estado" htmlFor="pstatus">
            <Select value={form.status} onValueChange={(v) => set("status", v as Player["status"])}>
              <SelectTrigger id="pstatus">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {options(playerStatus).map((o) => (
                  <SelectItem key={o.value} value={o.value}>
                    {o.label}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FormField>

          <DialogFooter className="gap-2">
            <Button type="button" variant="ghost" onClick={() => onOpenChange(false)}>
              Cancelar
            </Button>
            <Button type="submit" className="font-bold">
              {player ? "Guardar cambios" : "Registrar jugador"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
