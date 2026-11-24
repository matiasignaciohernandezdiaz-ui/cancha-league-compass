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
import type { Errors, Sanction } from "@/features/league/types";

const today = () => new Date().toISOString().slice(0, 10);

/** Sanción manual (informativa): jugador, torneo, partidos de suspensión y motivo. */
export function SanctionFormDialog({
  open,
  onOpenChange,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
}) {
  const { players, tournaments, getTeam, saveSanction } = useLeague();
  const blank = () => ({ playerId: "", tournamentId: "", matches: "1", reason: "", date: today() });
  const [form, setForm] = useState(blank);
  const [errors, setErrors] = useState<Errors<Sanction>>({});
  useEffect(() => {
    if (open) {
      setForm(blank());
      setErrors({});
    }
  }, [open]);
  const set = <K extends keyof ReturnType<typeof blank>>(k: K, v: string) =>
    setForm((f) => ({ ...f, [k]: v }));
  const player = players.find((p) => p.id === form.playerId);
  const options = tournaments.filter((t) => !player || t.teamIds.includes(player.teamId));
  const sorted = [...players].sort((a, b) => a.lastName.localeCompare(b.lastName, "es"));

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    const res = saveSanction({
      ...form,
      matches: form.matches.trim() === "" ? NaN : Number(form.matches),
    });
    if (!res.ok) {
      setErrors(res.errors);
      toast.error("Revisa los campos marcados.");
      return;
    }
    toast.success("Sanción registrada", {
      description: `${player?.firstName} ${player?.lastName} · ${res.item.matches} partido(s)`,
    });
    onOpenChange(false);
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[92vh] overflow-y-auto border-border bg-card sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="font-display text-2xl uppercase">Registrar sanción</DialogTitle>
          <DialogDescription>
            Sanción manual del organizador. Es informativa: no bloquea convocatorias.
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <FormField label="Jugador *" error={errors.playerId} htmlFor="sc-player">
            <Select
              value={form.playerId}
              onValueChange={(v) => setForm((f) => ({ ...f, playerId: v, tournamentId: "" }))}
            >
              <SelectTrigger id="sc-player" aria-invalid={!!errors.playerId}>
                <SelectValue placeholder="Selecciona un jugador" />
              </SelectTrigger>
              <SelectContent>
                {sorted.map((p) => (
                  <SelectItem key={p.id} value={p.id}>
                    {p.lastName}, {p.firstName} · {getTeam(p.teamId)?.short ?? "—"}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FormField>
          <FormField label="Torneo *" error={errors.tournamentId} htmlFor="sc-tour">
            <Select value={form.tournamentId} onValueChange={(v) => set("tournamentId", v)}>
              <SelectTrigger id="sc-tour" aria-invalid={!!errors.tournamentId}>
                <SelectValue placeholder="Selecciona un torneo de su equipo" />
              </SelectTrigger>
              <SelectContent>
                {options.map((t) => (
                  <SelectItem key={t.id} value={t.id}>
                    {t.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FormField>
          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Partidos de suspensión *" error={errors.matches} htmlFor="sc-matches">
              <Input
                id="sc-matches"
                type="number"
                inputMode="numeric"
                min={1}
                max={20}
                value={form.matches}
                onChange={(e) => set("matches", e.target.value)}
                aria-invalid={!!errors.matches}
              />
            </FormField>
            <FormField label="Fecha *" error={errors.date} htmlFor="sc-date">
              <Input
                id="sc-date"
                type="date"
                value={form.date}
                onChange={(e) => set("date", e.target.value)}
                aria-invalid={!!errors.date}
              />
            </FormField>
          </div>
          <FormField label="Motivo *" error={errors.reason} htmlFor="sc-reason">
            <Input
              id="sc-reason"
              value={form.reason}
              onChange={(e) => set("reason", e.target.value)}
              placeholder="Ej: Agresión al árbitro"
              aria-invalid={!!errors.reason}
            />
          </FormField>
          <DialogFooter className="gap-2">
            <Button type="button" variant="ghost" onClick={() => onOpenChange(false)}>
              Cancelar
            </Button>
            <Button type="submit" className="font-bold">
              Registrar sanción
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
