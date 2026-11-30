import { useEffect, useRef, useState } from "react";
import { withoutError } from "@/features/league/validation";
import { ArrowLeftRight, Goal, Plus, X } from "lucide-react";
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
import { Panel } from "@/components/common/Panel";
import { FormField } from "@/components/common/FormField";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import { useMatchEvents } from "@/features/league/server-data";
import { ServerNotice } from "@/components/common/ServerNotice";
import { eventTypeLabel, eventsOpen, type EventInput } from "@/features/league/match-rules";
import type { Match, MatchEvent, MatchEventType, Player } from "@/features/league/types";
import { useCan } from "@/features/auth/useCan";

const types = Object.keys(eventTypeLabel) as MatchEventType[];
const NONE = "__none__";

function EventIcon({ type }: { type: MatchEventType }) {
  if (type === "gol") return <Goal className="h-4 w-4 text-primary" />;
  if (type === "autogol") return <Goal className="h-4 w-4 text-destructive" />;
  if (type === "sustitucion") return <ArrowLeftRight className="h-4 w-4 text-secondary" />;
  return (
    <span
      className={`inline-block h-4 w-3 rounded-sm ${type === "amarilla" ? "bg-warning" : "bg-destructive"}`}
    />
  );
}

/** Línea de tiempo de eventos y formulario para registrarlos (solo con el partido en juego). */
export function MatchEventsPanel({ match }: { match: Match }) {
  const { players, getTeam } = useLeague();
  const { addEvent, removeEvent } = useActions();
  const matchEvents = useMatchEvents(match.id);
  const canOperate = useCan()("match.operate", { match });
  const open = eventsOpen(match) && canOperate;
  const own = [...matchEvents.events].sort((a, b) => a.minute - b.minute);
  const name = (id?: string) => {
    const p = players.find((x) => x.id === id);
    return p ? `${p.firstName} ${p.lastName}` : "Jugador eliminado";
  };
  const describe = (e: MatchEvent) => {
    if (e.type === "sustitucion") return `Entra ${name(e.playerInId)} · sale ${name(e.playerId)}`;
    const base = `${eventTypeLabel[e.type]}: ${name(e.playerId)}`;
    return e.assistPlayerId ? `${base} (asist. ${name(e.assistPlayerId)})` : base;
  };

  const blank = (): EventInput & { minuteText: string } => ({
    type: "gol",
    minute: 0,
    minuteText: "",
    teamId: match.homeId,
    playerId: "",
    assistPlayerId: undefined,
    playerInId: undefined,
  });
  const [form, setForm] = useState(blank);
  const [errors, setErrors] = useState<Partial<Record<keyof EventInput, string>>>({});
  // Al corregir un campo desaparece su error (el minuto se edita como texto).
  const prevForm = useRef(form);
  useEffect(() => {
    const prev = prevForm.current;
    prevForm.current = form;
    setErrors((e) => {
      let next = e;
      for (const k of Object.keys(form) as (keyof typeof form)[])
        if (form[k] !== prev[k]) next = withoutError(next, k === "minuteText" ? "minute" : k);
      return next;
    });
  }, [form]);
  const squad = (form.teamId === match.homeId ? match.homeSquad : match.awaySquad)
    .map((id) => players.find((p) => p.id === id))
    .filter((p): p is Player => !!p)
    .sort((a, b) => a.number - b.number);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    const { minuteText, ...input } = form;
    const res = await addEvent(match.id, {
      ...input,
      minute: minuteText.trim() === "" ? NaN : Number(minuteText),
    });
    if (!res.ok) {
      setErrors(res.errors);
      toast.error(res.message ?? res.errors.type ?? "Revisa los datos del evento.");
      return;
    }
    toast.success(`${eventTypeLabel[form.type]} registrado`, {
      description: `${minuteText}' · ${name(form.playerId)}`,
    });
    setErrors({});
    setForm({ ...blank(), type: form.type, teamId: form.teamId });
  };

  const playerSelect = (
    key: "playerId" | "assistPlayerId" | "playerInId",
    label: string,
    optional = false,
  ) => (
    <FormField label={label} error={errors[key]} htmlFor={`ev-${key}`}>
      <Select
        value={form[key] ?? (optional ? NONE : "")}
        onValueChange={(v) => setForm((f) => ({ ...f, [key]: v === NONE ? undefined : v }))}
      >
        <SelectTrigger id={`ev-${key}`} aria-invalid={!!errors[key]}>
          <SelectValue placeholder="Selecciona un jugador" />
        </SelectTrigger>
        <SelectContent>
          {optional && <SelectItem value={NONE}>Sin asistencia</SelectItem>}
          {squad.map((p) => (
            <SelectItem key={p.id} value={p.id}>
              #{p.number} · {p.firstName} {p.lastName}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </FormField>
  );

  return (
    <Panel title={`Eventos (${own.length})`}>
      {matchEvents.loading || matchEvents.error ? (
        <ServerNotice state={matchEvents} />
      ) : own.length === 0 ? (
        <p className="py-6 text-center text-sm text-muted-foreground">
          {open
            ? "Registra los goles, tarjetas y cambios del partido."
            : match.status === "programado"
              ? "Inicia el partido para registrar eventos."
              : "Este partido no tiene eventos registrados."}
        </p>
      ) : (
        <div className="space-y-2">
          {own.map((e) => {
            const team = getTeam(e.teamId);
            return (
              <div key={e.id} className="flex items-center gap-3 rounded-xl bg-surface/50 p-3">
                <span className="grid h-10 w-10 shrink-0 place-items-center rounded-lg bg-background font-display text-lg font-extrabold text-primary">
                  {e.minute}'
                </span>
                <EventIcon type={e.type} />
                <p className="min-w-0 flex-1 text-sm font-semibold">{describe(e)}</p>
                <span className="text-xs text-muted-foreground">{team?.short ?? "—"}</span>
                {open && (
                  <Button
                    size="icon"
                    variant="ghost"
                    className="h-8 w-8 text-destructive hover:text-destructive"
                    onClick={async () => {
                      const res = await removeEvent(match.id, e.id);
                      if (!res.ok) toast.error("No se pudo eliminar", { description: res.error });
                    }}
                    aria-label={`Eliminar evento del minuto ${e.minute}`}
                  >
                    <X />
                  </Button>
                )}
              </div>
            );
          })}
        </div>
      )}

      {open && (
        <form
          onSubmit={submit}
          noValidate
          className="mt-4 space-y-4 rounded-xl border border-border bg-surface/50 p-3"
        >
          <div className="grid gap-4 sm:grid-cols-3">
            <FormField label="Evento" error={errors.type} htmlFor="ev-type">
              <Select
                value={form.type}
                onValueChange={(v) =>
                  setForm((f) => ({
                    ...f,
                    type: v as MatchEventType,
                    assistPlayerId: undefined,
                    playerInId: undefined,
                  }))
                }
              >
                <SelectTrigger id="ev-type">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {types.map((t) => (
                    <SelectItem key={t} value={t}>
                      {eventTypeLabel[t]}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FormField>
            <FormField label="Equipo" error={errors.teamId} htmlFor="ev-team">
              <Select
                value={form.teamId}
                onValueChange={(v) =>
                  setForm((f) => ({
                    ...f,
                    teamId: v,
                    playerId: "",
                    assistPlayerId: undefined,
                    playerInId: undefined,
                  }))
                }
              >
                <SelectTrigger id="ev-team">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {[match.homeId, match.awayId].map((id) => (
                    <SelectItem key={id} value={id}>
                      {getTeam(id)?.name ?? "—"}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FormField>
            <FormField label="Minuto" error={errors.minute} htmlFor="ev-minute">
              <Input
                id="ev-minute"
                type="number"
                inputMode="numeric"
                min={1}
                max={130}
                value={form.minuteText}
                onChange={(e) => setForm((f) => ({ ...f, minuteText: e.target.value }))}
                aria-invalid={!!errors.minute}
              />
            </FormField>
          </div>
          <div className="grid gap-4 sm:grid-cols-2">
            {playerSelect(
              "playerId",
              form.type === "sustitucion"
                ? "Sale"
                : form.type === "gol" || form.type === "autogol"
                  ? "Autor"
                  : "Jugador",
            )}
            {form.type === "gol" && playerSelect("assistPlayerId", "Asistencia", true)}
            {form.type === "sustitucion" && playerSelect("playerInId", "Entra")}
          </div>
          {form.type === "autogol" && (
            <p className="text-xs text-muted-foreground">
              El autogol suma al marcador del equipo rival.
            </p>
          )}
          <div className="flex justify-end">
            <Button type="submit" className="font-bold">
              <Plus /> Registrar evento
            </Button>
          </div>
        </form>
      )}
    </Panel>
  );
}
