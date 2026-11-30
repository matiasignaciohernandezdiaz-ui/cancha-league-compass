import { useEffect, useMemo, useState } from "react";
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
import { useActions } from "@/features/league/actions";
import { useLeague, type MatchInput } from "@/features/league/store";
import { useReferees } from "@/features/league/server-data";
import { ServerNotice } from "@/components/common/ServerNotice";
import { groupName } from "@/features/league/match-rules";
import type { Errors, Match, MatchStage, Tournament } from "@/features/league/types";
import { withoutError } from "@/features/league/validation";

const NONE = "__none__";
type Form = Omit<MatchInput, "round" | "group"> & { round: string; group: string };

const stagesFor = (t: Tournament | undefined): MatchStage[] =>
  !t
    ? ["liga"]
    : t.format === "liga"
      ? ["liga"]
      : t.format === "eliminacion"
        ? ["eliminatoria"]
        : ["grupo", "eliminatoria"];
const stageLabel: Record<MatchStage, string> = {
  liga: "Liga",
  grupo: "Fase de grupos",
  eliminatoria: "Eliminatoria",
};

/** Programar o reprogramar un partido (equipos, etapa, fecha, hora y sede). */
export function MatchFormDialog({
  open,
  onOpenChange,
  match,
  defaultTournamentId,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  match?: Match | undefined;
  defaultTournamentId?: string | undefined;
}) {
  const { tournaments, getTeam } = useLeague();
  const refereeData = useReferees();
  const { referees } = refereeData;
  const { saveMatch } = useActions();
  const running = tournaments.filter(
    (t) => t.status === "en-curso" || t.id === match?.tournamentId,
  );
  const [errors, setErrors] = useState<Errors<Match>>({});
  const blank = (): Form => {
    const t = tournaments.find((x) => x.id === defaultTournamentId) ?? running[0];
    return {
      tournamentId: t?.id ?? "",
      stage: stagesFor(t)[0]!,
      round: "1",
      group: "0",
      homeId: "",
      awayId: "",
      date: "",
      time: "16:00",
      venue: "",
      refereeId: undefined,
    };
  };
  const [form, setForm] = useState<Form>(blank);

  useEffect(() => {
    if (!open) return;
    setErrors({});
    if (match)
      setForm({
        tournamentId: match.tournamentId,
        stage: match.stage,
        round: String(match.round),
        group: String(match.group ?? 0),
        homeId: match.homeId,
        awayId: match.awayId,
        date: match.date,
        time: match.time,
        venue: match.venue,
        refereeId: match.refereeId,
      });
    else setForm(blank());
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, match]);

  const t = tournaments.find((x) => x.id === form.tournamentId);
  const set = <K extends keyof Form>(k: K, v: Form[K]) => {
    setForm((f) => ({ ...f, [k]: v }));
    setErrors((e) => withoutError(e, k));
  };
  const eligible = useMemo(() => {
    if (!t) return [];
    const ids = form.stage === "grupo" ? (t.groups?.[Number(form.group)] ?? []) : t.teamIds;
    return ids.map((id) => getTeam(id)).filter((x) => x !== undefined);
  }, [t, form.stage, form.group, getTeam]);

  const chooseTournament = (id: string) => {
    const nt = tournaments.find((x) => x.id === id);
    setForm((f) => ({ ...f, tournamentId: id, stage: stagesFor(nt)[0]!, homeId: "", awayId: "" }));
  };

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    const res = await saveMatch(
      {
        ...form,
        round: form.round.trim() === "" ? NaN : Number(form.round),
        group: form.stage === "grupo" ? Number(form.group) : undefined,
      },
      match?.id,
    );
    if (!res.ok) {
      setErrors(res.errors);
      toast.error(res.message ?? res.errors.status ?? "Revisa los campos marcados.");
      return;
    }
    toast.success(match ? "Partido reprogramado" : "Partido programado", {
      description: `${getTeam(res.item.homeId)?.name} vs ${getTeam(res.item.awayId)?.name}`,
    });
    onOpenChange(false);
  };

  const teamSelect = (key: "homeId" | "awayId", label: string) => (
    <FormField label={label} error={errors[key]} htmlFor={`m${key}`}>
      <Select value={form[key]} onValueChange={(v) => set(key, v)} disabled={!t}>
        <SelectTrigger id={`m${key}`} aria-invalid={!!errors[key]}>
          <SelectValue placeholder="Selecciona un equipo" />
        </SelectTrigger>
        <SelectContent>
          {eligible.map((x) => (
            <SelectItem key={x.id} value={x.id}>
              {x.name}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </FormField>
  );

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent className="max-h-[92vh] overflow-y-auto border-border bg-card sm:max-w-lg">
        <DialogHeader>
          <DialogTitle className="font-display text-2xl uppercase">
            {match ? "Reprogramar partido" : "Programar partido"}
          </DialogTitle>
          <DialogDescription>
            {running.length
              ? "Los campos marcados con * son obligatorios. El marcador se registra con los eventos del partido."
              : "No hay torneos en curso: activa un torneo para programar partidos."}
          </DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          <FormField label="Torneo *" error={errors.tournamentId} htmlFor="mtour">
            <Select value={form.tournamentId} onValueChange={chooseTournament} disabled={!!match}>
              <SelectTrigger id="mtour" aria-invalid={!!errors.tournamentId}>
                <SelectValue placeholder="Selecciona un torneo en curso" />
              </SelectTrigger>
              <SelectContent>
                {running.map((x) => (
                  <SelectItem key={x.id} value={x.id}>
                    {x.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FormField>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Etapa *" error={errors.stage} htmlFor="mstage">
              <Select
                value={form.stage}
                onValueChange={(v) =>
                  setForm((f) => ({ ...f, stage: v as MatchStage, homeId: "", awayId: "" }))
                }
                disabled={stagesFor(t).length < 2}
              >
                <SelectTrigger id="mstage">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {stagesFor(t).map((s) => (
                    <SelectItem key={s} value={s}>
                      {stageLabel[s]}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FormField>
            <FormField
              label={form.stage === "eliminatoria" ? "Ronda *" : "Fecha (jornada) *"}
              error={errors.round}
              htmlFor="mround"
            >
              <Input
                id="mround"
                type="number"
                inputMode="numeric"
                min={1}
                value={form.round}
                onChange={(e) => set("round", e.target.value)}
                aria-invalid={!!errors.round}
              />
            </FormField>
          </div>

          {form.stage === "grupo" && (
            <FormField label="Grupo *" error={errors.group} htmlFor="mgroup">
              <Select
                value={form.group}
                onValueChange={(v) => setForm((f) => ({ ...f, group: v, homeId: "", awayId: "" }))}
              >
                <SelectTrigger id="mgroup" aria-invalid={!!errors.group}>
                  <SelectValue placeholder="Asigna los grupos en el torneo" />
                </SelectTrigger>
                <SelectContent>
                  {(t?.groups ?? []).map((_, g) => (
                    <SelectItem key={g} value={String(g)}>
                      {groupName(g)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FormField>
          )}

          <div className="grid gap-4 sm:grid-cols-2">
            {teamSelect("homeId", "Local *")}
            {teamSelect("awayId", "Visitante *")}
          </div>

          <div className="grid gap-4 sm:grid-cols-2">
            <FormField label="Fecha *" error={errors.date} htmlFor="mdate">
              <Input
                id="mdate"
                type="date"
                value={form.date}
                onChange={(e) => set("date", e.target.value)}
                aria-invalid={!!errors.date}
              />
            </FormField>
            <FormField label="Hora *" error={errors.time} htmlFor="mtime">
              <Input
                id="mtime"
                type="time"
                value={form.time}
                onChange={(e) => set("time", e.target.value)}
                aria-invalid={!!errors.time}
              />
            </FormField>
          </div>
          <FormField label="Estadio o ubicación" error={errors.venue} htmlFor="mvenue">
            <Input
              id="mvenue"
              value={form.venue}
              onChange={(e) => set("venue", e.target.value)}
              placeholder="Ej: Cancha Municipal 1"
            />
          </FormField>

          <FormField label="Árbitro / planillero" error={errors.refereeId} htmlFor="mref">
            <Select
              value={form.refereeId ?? NONE}
              onValueChange={(v) => set("refereeId", v === NONE ? undefined : v)}
            >
              <SelectTrigger id="mref" aria-invalid={!!errors.refereeId}>
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value={NONE}>Sin asignar</SelectItem>
                {form.refereeId && !referees.some((u) => u.id === form.refereeId) && (
                  <SelectItem value={form.refereeId}>
                    Árbitro {refereeData.nameOf(form.refereeId)}
                  </SelectItem>
                )}
                {referees.map((u) => (
                  <SelectItem key={u.id} value={u.id}>
                    {u.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            {refereeData.error && <ServerNotice state={refereeData} />}
            {!refereeData.error && !refereeData.loading && referees.length === 0 && (
              <p className="mt-1 text-xs text-muted-foreground">
                No hay árbitros activos registrados.
              </p>
            )}
          </FormField>

          <DialogFooter className="gap-2">
            <Button type="button" variant="ghost" onClick={() => onOpenChange(false)}>
              Cancelar
            </Button>
            <Button type="submit" className="font-bold" disabled={!running.length}>
              {match ? "Guardar cambios" : "Programar partido"}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
