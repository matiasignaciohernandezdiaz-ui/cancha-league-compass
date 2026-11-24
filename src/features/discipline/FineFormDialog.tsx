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
import { formatCLP } from "@/features/league/discipline-rules";
import type { Errors, Fine } from "@/features/league/types";

const today = () => new Date().toISOString().slice(0, 10);
type Target = "jugador" | "equipo";

/** Multa manual en CLP a un jugador o a un equipo (sin cobros reales). */
export function FineFormDialog({
  open,
  onOpenChange,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
}) {
  const { players, teams, getTeam, saveFine } = useLeague();
  const blank = () => ({
    target: "jugador" as Target,
    playerId: "",
    teamId: "",
    amount: "",
    reason: "",
    date: today(),
  });
  const [form, setForm] = useState(blank);
  const [errors, setErrors] = useState<Errors<Fine>>({});
  useEffect(() => {
    if (open) {
      setForm(blank());
      setErrors({});
    }
  }, [open]);
  const sorted = [...players].sort((a, b) => a.lastName.localeCompare(b.lastName, "es"));

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    const res = saveFine({
      playerId: form.target === "jugador" ? form.playerId : undefined,
      teamId: form.target === "equipo" ? form.teamId : undefined,
      amount: form.amount.trim() === "" ? NaN : Number(form.amount),
      reason: form.reason,
      date: form.date,
      status: "pendiente",
    });
    if (!res.ok) {
      setErrors(res.errors);
      toast.error("Revisa los campos marcados.");
      return;
    }
    toast.success("Multa registrada", { description: formatCLP(res.item.amount) });
    onOpenChange(false);
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[92vh] overflow-y-auto border-border bg-card sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="font-display text-2xl uppercase">Registrar multa</DialogTitle>
          <DialogDescription>
            Monto en pesos chilenos. Se registra como pendiente.
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <FormField label="Destinatario *" htmlFor="fn-target">
            <Select
              value={form.target}
              onValueChange={(v) => setForm((f) => ({ ...f, target: v as Target }))}
            >
              <SelectTrigger id="fn-target">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="jugador">Jugador</SelectItem>
                <SelectItem value="equipo">Equipo</SelectItem>
              </SelectContent>
            </Select>
          </FormField>
          {form.target === "jugador" ? (
            <FormField label="Jugador *" error={errors.playerId} htmlFor="fn-player">
              <Select
                value={form.playerId}
                onValueChange={(v) => setForm((f) => ({ ...f, playerId: v }))}
              >
                <SelectTrigger id="fn-player" aria-invalid={!!errors.playerId}>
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
          ) : (
            <FormField label="Equipo *" error={errors.teamId ?? errors.playerId} htmlFor="fn-team">
              <Select
                value={form.teamId}
                onValueChange={(v) => setForm((f) => ({ ...f, teamId: v }))}
              >
                <SelectTrigger id="fn-team" aria-invalid={!!errors.teamId}>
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
          )}
          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Monto (CLP) *" error={errors.amount} htmlFor="fn-amount">
              <Input
                id="fn-amount"
                type="number"
                inputMode="numeric"
                min={1}
                value={form.amount}
                onChange={(e) => setForm((f) => ({ ...f, amount: e.target.value }))}
                placeholder="Ej: 15000"
                aria-invalid={!!errors.amount}
              />
            </FormField>
            <FormField label="Fecha *" error={errors.date} htmlFor="fn-date">
              <Input
                id="fn-date"
                type="date"
                value={form.date}
                onChange={(e) => setForm((f) => ({ ...f, date: e.target.value }))}
                aria-invalid={!!errors.date}
              />
            </FormField>
          </div>
          <FormField label="Motivo *" error={errors.reason} htmlFor="fn-reason">
            <Input
              id="fn-reason"
              value={form.reason}
              onChange={(e) => setForm((f) => ({ ...f, reason: e.target.value }))}
              placeholder="Ej: Inasistencia a la fecha"
              aria-invalid={!!errors.reason}
            />
          </FormField>
          <DialogFooter className="gap-2">
            <Button type="button" variant="ghost" onClick={() => onOpenChange(false)}>
              Cancelar
            </Button>
            <Button type="submit" className="font-bold">
              Registrar multa
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
