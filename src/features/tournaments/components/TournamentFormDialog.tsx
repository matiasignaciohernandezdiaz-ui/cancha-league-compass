import { useEffect, useState } from "react";
import { Info } from "lucide-react";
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
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { FormField } from "@/components/common/FormField";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import { formatLabel } from "@/features/league/labels";
import {
  formatLocked,
  formatRuleError,
  inscriptionsOpen,
} from "@/features/league/tournament-rules";
import type { Errors, Tournament, TournamentFormat } from "@/features/league/types";
import { withoutError } from "@/features/league/validation";

type TournamentForm = Omit<Tournament, "id" | "groupCount" | "qualifiersPerGroup"> & {
  groupCount: string;
  qualifiersPerGroup: string;
};

const formats = Object.keys(formatLabel) as TournamentFormat[];
const toNum = (s: string) => (s.trim() === "" ? undefined : Number(s));

export function TournamentFormDialog({
  open,
  onOpenChange,
  tournament,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  tournament?: Tournament | undefined;
}) {
  const { teams, seasons, matches } = useLeague();
  const { saveTournament } = useActions();
  const [errors, setErrors] = useState<Errors<Tournament>>({});
  const defaultSeason = seasons.find((s) => s.status === "en-curso")?.id ?? seasons[0]?.id ?? "";
  const blank = (): TournamentForm => ({
    name: "",
    description: "",
    seasonId: defaultSeason,
    format: "liga",
    startDate: "",
    endDate: "",
    status: "borrador",
    teamIds: [],
    groupCount: "2",
    qualifiersPerGroup: "2",
  });
  const [form, setForm] = useState<TournamentForm>(blank);

  useEffect(() => {
    if (!open) return;
    setErrors({});
    if (tournament) {
      const { id: _id, groupCount, qualifiersPerGroup, ...rest } = tournament;
      setForm({
        ...rest,
        groupCount: String(groupCount ?? 2),
        qualifiersPerGroup: String(qualifiersPerGroup ?? 2),
      });
    } else setForm(blank());
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, tournament]);

  const set = <K extends keyof TournamentForm>(k: K, v: TournamentForm[K]) => {
    setForm((f) => ({ ...f, [k]: v }));
    setErrors((e) => withoutError(e, k));
  };
  const lockedFormat = formatLocked(tournament, matches);
  const canEnroll = !tournament || inscriptionsOpen(tournament);

  const toInput = (): Omit<Tournament, "id"> => ({
    ...form,
    groupCount: form.format === "grupos" ? toNum(form.groupCount) : undefined,
    qualifiersPerGroup: form.format === "grupos" ? toNum(form.qualifiersPerGroup) : undefined,
  });
  const ruleHint = formatRuleError(toInput());

  const toggleTeam = (id: string, on: boolean) =>
    set("teamIds", on ? [...form.teamIds, id] : form.teamIds.filter((x) => x !== id));

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    const res = await saveTournament(toInput(), tournament?.id);
    if (!res.ok) {
      setErrors(res.errors);
      toast.error(res.message ?? "Revisa los campos marcados.");
      return;
    }
    toast.success(tournament ? "Torneo actualizado" : "Torneo creado", {
      description: res.item.name,
    });
    onOpenChange(false);
  };

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[92vh] overflow-y-auto border-border bg-card sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="font-display text-2xl uppercase">
            {tournament ? "Editar torneo" : "Crear torneo"}
          </DialogTitle>
          <DialogDescription>Los campos marcados con * son obligatorios.</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <FormField label="Nombre *" error={errors.name} htmlFor="tname">
            <Input
              id="tname"
              value={form.name}
              onChange={(e) => set("name", e.target.value)}
              placeholder="Ej: Apertura 2027"
              aria-invalid={!!errors.name}
            />
          </FormField>
          <FormField label="Descripción" error={errors.description} htmlFor="tdesc">
            <Textarea
              id="tdesc"
              rows={3}
              value={form.description}
              onChange={(e) => set("description", e.target.value)}
              placeholder="Modalidad, sede, premios…"
            />
          </FormField>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Temporada *" error={errors.seasonId} htmlFor="tseason">
              <Select value={form.seasonId} onValueChange={(v) => set("seasonId", v)}>
                <SelectTrigger id="tseason" aria-invalid={!!errors.seasonId}>
                  <SelectValue placeholder="Selecciona una temporada" />
                </SelectTrigger>
                <SelectContent>
                  {seasons.map((s) => (
                    <SelectItem key={s.id} value={s.id}>
                      {s.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FormField>
            <FormField label="Formato *" error={errors.format} htmlFor="tformat">
              <Select
                value={form.format}
                onValueChange={(v) => set("format", v as TournamentFormat)}
                disabled={lockedFormat}
              >
                <SelectTrigger id="tformat">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {formats.map((f) => (
                    <SelectItem key={f} value={f}>
                      {formatLabel[f]}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FormField>
          </div>

          {form.format === "grupos" && (
            <div className="grid gap-4 sm:grid-cols-2">
              <FormField label="Grupos *" error={errors.groupCount} htmlFor="tgroups">
                <Input
                  id="tgroups"
                  type="number"
                  inputMode="numeric"
                  min={2}
                  max={8}
                  value={form.groupCount}
                  disabled={lockedFormat}
                  onChange={(e) => set("groupCount", e.target.value)}
                  aria-invalid={!!errors.groupCount}
                />
              </FormField>
              <FormField
                label="Clasificados por grupo *"
                error={errors.qualifiersPerGroup}
                htmlFor="tqual"
              >
                <Input
                  id="tqual"
                  type="number"
                  inputMode="numeric"
                  min={1}
                  max={4}
                  value={form.qualifiersPerGroup}
                  disabled={lockedFormat}
                  onChange={(e) => set("qualifiersPerGroup", e.target.value)}
                  aria-invalid={!!errors.qualifiersPerGroup}
                />
              </FormField>
            </div>
          )}

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Fecha de inicio *" error={errors.startDate} htmlFor="tstart">
              <Input
                id="tstart"
                type="date"
                value={form.startDate}
                onChange={(e) => set("startDate", e.target.value)}
                aria-invalid={!!errors.startDate}
              />
            </FormField>
            <FormField label="Fecha de término *" error={errors.endDate} htmlFor="tend">
              <Input
                id="tend"
                type="date"
                value={form.endDate}
                onChange={(e) => set("endDate", e.target.value)}
                aria-invalid={!!errors.endDate}
              />
            </FormField>
          </div>

          <FormField
            label={`Equipos participantes (${form.teamIds.length})`}
            error={errors.teamIds}
          >
            {canEnroll ? (
              <div className="grid max-h-48 gap-1 overflow-y-auto rounded-xl border border-border bg-surface/50 p-2 sm:grid-cols-2">
                {teams.map((t) => {
                  const id = `tteam-${t.id}`;
                  return (
                    <label
                      key={t.id}
                      htmlFor={id}
                      className="flex cursor-pointer items-center gap-2.5 rounded-lg p-2 hover:bg-surface"
                    >
                      <Checkbox
                        id={id}
                        checked={form.teamIds.includes(t.id)}
                        onCheckedChange={(c) => toggleTeam(t.id, c === true)}
                      />
                      <TeamCrest team={t} size="sm" />
                      <span className="truncate text-sm font-medium">{t.name}</span>
                    </label>
                  );
                })}
              </div>
            ) : (
              <p className="text-sm text-muted-foreground">
                Las inscripciones están cerradas: el torneo ya fue activado.
              </p>
            )}
          </FormField>

          {(lockedFormat || ruleHint) && (
            <p className="flex gap-2 text-xs text-muted-foreground">
              <Info className="h-4 w-4 shrink-0" />
              {lockedFormat
                ? "El formato no se puede cambiar porque el torneo ya está activo o tiene partidos."
                : `Para activar el torneo: ${ruleHint}`}
            </p>
          )}

          <DialogFooter className="gap-2">
            <Button type="button" variant="ghost" onClick={() => onOpenChange(false)}>
              Cancelar
            </Button>
            <Button type="submit" className="font-bold">
              {tournament ? "Guardar cambios" : "Crear torneo"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
