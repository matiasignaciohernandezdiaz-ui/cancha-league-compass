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
import { withoutError } from "@/features/league/validation";

const today = () => new Date().toISOString().slice(0, 10);

/** Sanción manual (informativa): jugador, torneo, partidos de suspensión y motivo. */
export function SanctionFormDialog({
  open,
  onOpenChange,
  sanction,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  /** Si se pasa, el diálogo edita esa sanción manual. */
  sanction?: Sanction | undefined;
}) {
  const { players, tournaments, getTeam, saveSanction } = useLeague();
  const blank = () => ({ playerId: "", tournamentId: "", matches: "1", reason: "", date: today() });
  const [form, setForm] = useState(blank);
  const [errors, setErrors] = useState<Errors<Sanction>>({});
  useEffect(() => {
    if (open) {
      setForm(
        sanction
          ? {
              playerId: sanction.playerId,
              tournamentId: sanction.tournamentId,
              matches: String(sanction.matches),
              reason: sanction.reason,
              date: sanction.date,
            }
          : blank(),
      );
      setErrors({});
    }
  }, [open, sanction]);
  const set = <K extends keyof ReturnType<typeof blank>>(k: K, v: string) => {
    setForm((f) => ({ ...f, [k]: v }));
    setErrors((e) => withoutError(e, k));
  };
  const player = players.find((p) => p.id === form.playerId);
  // Equipo de la sanción: el guardado al registrarla (si es el mismo jugador) o el actual.
  const sanctionTeam =
    sanction && sanction.playerId === form.playerId && sanction.teamId
      ? sanction.teamId
      : player?.teamId;
  const options = tournaments.filter((t) => !player || t.teamIds.includes(sanctionTeam ?? ""));
  const sorted = [...players].sort((a, b) => a.lastName.localeCompare(b.lastName, "es"));

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    const res = saveSanction(
      { ...form, matches: form.matches.trim() === "" ? NaN : Number(form.matches) },
      sanction?.id,
    );
    if (!res.ok) {
      setErrors(res.errors);
      toast.error("Revisa los campos marcados.");
      return;
    }
    toast.success(sanction ? "Sanción actualizada" : "Sanción registrada", {
      description: `${player?.firstName} ${player?.lastName} · ${res.item.matches} partido(s)`,
    });
    onOpenChange(false);
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[92vh] overflow-y-auto border-border bg-card sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="font-display text-2xl uppercase">
            {sanction ? "Editar sanción" : "Registrar sanción"}
          </DialogTitle>
          <DialogDescription>
            Sanción manual del organizador. Es informativa: no bloquea convocatorias.
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <FormField label="Jugador *" error={errors.playerId} htmlFor="sc-player">
            <Select
              value={form.playerId}
              onValueChange={(v) => {
                setForm((f) => ({ ...f, playerId: v, tournamentId: "" }));
                setErrors((e) => withoutError(withoutError(e, "playerId"), "tournamentId"));
              }}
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
              {sanction ? "Guardar cambios" : "Registrar sanción"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
