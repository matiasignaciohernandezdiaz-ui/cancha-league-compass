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
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useTeams } from "../store";
import type { TeamInput, TeamRecord } from "../types";
import type { TeamErrors } from "../validation";
import { shortCode } from "../validation";
import { teamStatusOptions } from "./TeamStatusBadge";
import { withoutError } from "@/features/league/validation";

const empty: TeamInput = {
  name: "",
  coach: "",
  description: "",
  color: "#35E66B",
  status: "activo",
};
const presets = ["#35E66B", "#7949E8", "#3BA7F5", "#F5A524", "#EF4444", "#F2D544", "#E5E7EB"];

export function TeamFormDialog({
  open,
  onOpenChange,
  team,
  onSaved,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  team?: TeamRecord | undefined;
  onSaved?: (t: TeamRecord) => void;
}) {
  const { createTeam, updateTeam } = useTeams();
  const [form, setForm] = useState<TeamInput>(empty);
  const [errors, setErrors] = useState<TeamErrors>({});

  useEffect(() => {
    if (!open) return;
    setErrors({});
    if (team) {
      const { id: _id, createdAt: _c, short: _s, ...rest } = team;
      setForm(rest);
    } else setForm(empty);
  }, [open, team]);

  const set = <K extends keyof TeamInput>(k: K, v: TeamInput[K]) => {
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
    reader.onload = () => set("crestUrl", String(reader.result));
    reader.readAsDataURL(file);
  };

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    const res = team ? updateTeam(team.id, form) : createTeam(form);
    if (!res.ok) {
      setErrors(res.errors);
      toast.error("Revisa los campos marcados.");
      return;
    }
    toast.success(team ? "Equipo actualizado" : "Equipo registrado", {
      description: res.item.name,
    });
    onOpenChange(false);
    onSaved?.(res.item);
  };

  const preview = {
    short: form.name ? shortCode(form.name) : "EQP",
    color: form.color,
    crestUrl: form.crestUrl,
    name: form.name,
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[92vh] overflow-y-auto border-border bg-card sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="font-display text-2xl uppercase">
            {team ? "Editar equipo" : "Registrar equipo"}
          </DialogTitle>
          <DialogDescription>Los campos marcados con * son obligatorios.</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <div className="flex items-center gap-4 rounded-xl border border-border bg-surface/50 p-3">
            <TeamCrest team={preview} size="lg" />
            <div className="flex flex-wrap gap-2">
              <Button
                type="button"
                variant="outline"
                size="sm"
                asChild
                className="cursor-pointer border-border"
              >
                <label>
                  <ImagePlus /> Subir escudo
                  <input
                    type="file"
                    accept="image/*"
                    className="sr-only"
                    onChange={(e) => onFile(e.target.files?.[0])}
                  />
                </label>
              </Button>
              {form.crestUrl && (
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  onClick={() => set("crestUrl", undefined)}
                >
                  <X /> Quitar
                </Button>
              )}
            </div>
          </div>

          <Field label="Nombre del equipo *" error={errors.name} htmlFor="tname">
            <Input
              id="tname"
              value={form.name}
              onChange={(e) => set("name", e.target.value)}
              placeholder="Ej: Halcones FC"
              aria-invalid={!!errors.name}
            />
          </Field>
          <Field label="Entrenador" error={errors.coach} htmlFor="tcoach">
            <Input
              id="tcoach"
              value={form.coach}
              onChange={(e) => set("coach", e.target.value)}
              placeholder="Nombre del entrenador"
            />
          </Field>
          <Field label="Descripción" error={errors.description} htmlFor="tdesc">
            <Textarea
              id="tdesc"
              rows={3}
              value={form.description}
              onChange={(e) => set("description", e.target.value)}
              placeholder="Historia, estilo de juego…"
            />
          </Field>
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label="Color principal">
              <div className="flex flex-wrap items-center gap-2">
                {presets.map((c) => (
                  <button
                    key={c}
                    type="button"
                    aria-label={`Color ${c}`}
                    onClick={() => set("color", c)}
                    className={`h-7 w-7 rounded-full border-2 ${form.color === c ? "border-foreground" : "border-transparent"}`}
                    style={{ background: c }}
                  />
                ))}
                <input
                  type="color"
                  aria-label="Color personalizado"
                  value={form.color.startsWith("#") ? form.color : "#35E66B"}
                  onChange={(e) => set("color", e.target.value)}
                  className="h-7 w-7 cursor-pointer rounded-full border-0 bg-transparent"
                />
              </div>
            </Field>
            <Field label="Estado">
              <Select
                value={form.status}
                onValueChange={(v) => set("status", v as TeamInput["status"])}
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {teamStatusOptions.map((o) => (
                    <SelectItem key={o.value} value={o.value}>
                      {o.label}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </Field>
          </div>
          <DialogFooter className="gap-2">
            <Button type="button" variant="ghost" onClick={() => onOpenChange(false)}>
              Cancelar
            </Button>
            <Button type="submit" className="font-bold">
              {team ? "Guardar cambios" : "Registrar equipo"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

function Field({
  label,
  error,
  htmlFor,
  children,
}: {
  label: string;
  error?: string | undefined;
  htmlFor?: string;
  children: React.ReactNode;
}) {
  return (
    <div className="space-y-1.5">
      <Label
        htmlFor={htmlFor}
        className="text-xs font-semibold uppercase tracking-wider text-muted-foreground"
      >
        {label}
      </Label>
      {children}
      {error && <p className="text-xs font-medium text-destructive">{error}</p>}
    </div>
  );
}
