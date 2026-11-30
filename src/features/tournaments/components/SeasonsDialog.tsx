import { useEffect, useState } from "react";
import { Pencil, Plus, Trash2 } from "lucide-react";
import { toast } from "sonner";
import {
  Dialog,
  DialogContent,
  DialogDescription,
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
import { Pill } from "@/components/common/Pill";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import { fmtDate, options, seasonStatus } from "@/features/league/labels";
import type { Errors, Season, SeasonStatus } from "@/features/league/types";
import { withoutError } from "@/features/league/validation";

const empty: Omit<Season, "id"> = { name: "", startDate: "", endDate: "", status: "planificada" };

/** Gestión de temporadas (crear, editar, eliminar si no tiene torneos). */
export function SeasonsDialog({
  open,
  onOpenChange,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
}) {
  const { seasons, tournaments } = useLeague();
  const { saveSeason, deleteSeason } = useActions();
  const [editingId, setEditingId] = useState<string | undefined>();
  const [form, setForm] = useState(empty);
  const [errors, setErrors] = useState<Errors<Season>>({});
  const [deleting, setDeleting] = useState<Season | null>(null);
  useEffect(() => {
    if (open) {
      setEditingId(undefined);
      setForm(empty);
      setErrors({});
    }
  }, [open]);

  const set = <K extends keyof typeof form>(k: K, v: (typeof form)[K]) => {
    setForm((f) => ({ ...f, [k]: v }));
    setErrors((e) => withoutError(e, k));
  };
  const edit = (s: Season) => {
    const { id, ...rest } = s;
    setEditingId(id);
    setForm(rest);
    setErrors({});
  };
  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    const res = await saveSeason(form, editingId);
    if (!res.ok) {
      setErrors(res.errors);
      toast.error(res.message ?? "Revisa los campos marcados.");
      return;
    }
    toast.success(editingId ? "Temporada actualizada" : "Temporada creada", {
      description: res.item.name,
    });
    setEditingId(undefined);
    setForm(empty);
    setErrors({});
  };
  const used = (id: string) => tournaments.filter((t) => t.seasonId === id).length;

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[92vh] overflow-y-auto border-border bg-card sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="font-display text-2xl uppercase">Temporadas</DialogTitle>
          <DialogDescription>Solo se eliminan temporadas sin torneos asociados.</DialogDescription>
        </DialogHeader>

        <div className="space-y-2">
          {seasons.map((s) => (
            <div key={s.id} className="flex items-center gap-3 rounded-xl bg-surface/50 p-3">
              <div className="min-w-0 flex-1">
                <p className="truncate text-sm font-semibold">{s.name}</p>
                <p className="text-xs text-muted-foreground">
                  {fmtDate(s.startDate)} – {fmtDate(s.endDate)} · {used(s.id)} torneos
                </p>
              </div>
              <Pill tone={seasonStatus[s.status].tone}>{seasonStatus[s.status].label}</Pill>
              <Button
                size="icon"
                variant="ghost"
                className="h-8 w-8"
                onClick={() => edit(s)}
                aria-label={`Editar ${s.name}`}
              >
                <Pencil />
              </Button>
              <Button
                size="icon"
                variant="ghost"
                className="h-8 w-8 text-destructive hover:text-destructive"
                onClick={() => setDeleting(s)}
                aria-label={`Eliminar ${s.name}`}
              >
                <Trash2 />
              </Button>
            </div>
          ))}
        </div>

        <form
          onSubmit={submit}
          noValidate
          className="space-y-4 rounded-xl border border-border bg-surface/50 p-3"
        >
          <p className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
            {editingId ? "Editar temporada" : "Nueva temporada"}
          </p>
          <FormField label="Nombre *" error={errors.name} htmlFor="sname">
            <Input
              id="sname"
              value={form.name}
              onChange={(e) => set("name", e.target.value)}
              placeholder="Ej: Temporada 2027"
              aria-invalid={!!errors.name}
            />
          </FormField>
          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Inicio *" error={errors.startDate} htmlFor="sstart">
              <Input
                id="sstart"
                type="date"
                value={form.startDate}
                onChange={(e) => set("startDate", e.target.value)}
                aria-invalid={!!errors.startDate}
              />
            </FormField>
            <FormField label="Término *" error={errors.endDate} htmlFor="send">
              <Input
                id="send"
                type="date"
                value={form.endDate}
                onChange={(e) => set("endDate", e.target.value)}
                aria-invalid={!!errors.endDate}
              />
            </FormField>
          </div>
          <FormField label="Estado" htmlFor="sstatus">
            <Select value={form.status} onValueChange={(v) => set("status", v as SeasonStatus)}>
              <SelectTrigger id="sstatus">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {options(seasonStatus).map((o) => (
                  <SelectItem key={o.value} value={o.value}>
                    {o.label}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FormField>
          <div className="flex justify-end gap-2">
            {editingId && (
              <Button
                type="button"
                variant="ghost"
                onClick={() => {
                  setEditingId(undefined);
                  setForm(empty);
                  setErrors({});
                }}
              >
                Cancelar edición
              </Button>
            )}
            <Button type="submit" className="font-bold">
              {editingId ? (
                "Guardar cambios"
              ) : (
                <>
                  <Plus /> Crear temporada
                </>
              )}
            </Button>
          </div>
        </form>

        <ConfirmDialog
          open={!!deleting}
          onOpenChange={(o) => !o && setDeleting(null)}
          title={`¿Eliminar ${deleting?.name ?? ""}?`}
          confirmLabel="Eliminar temporada"
          warning={
            deleting && used(deleting.id) > 0 ? (
              <p>
                Tiene {used(deleting.id)} torneos asociados: no se puede eliminar. Elimina o mueve
                esos torneos primero.
              </p>
            ) : undefined
          }
          onConfirm={async () => {
            if (!deleting) return;
            const res = await deleteSeason(deleting.id);
            if (res.ok) toast.success("Temporada eliminada", { description: deleting.name });
            else toast.error("No se pudo eliminar", { description: res.error });
            if (editingId === deleting.id) {
              setEditingId(undefined);
              setForm(empty);
            }
          }}
        />
      </DialogContent>
    </Dialog>
  );
}
