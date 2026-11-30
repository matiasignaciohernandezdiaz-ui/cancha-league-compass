import { useEffect, useState } from "react";
import { Link, useNavigate } from "@tanstack/react-router";
import {
  ArrowLeft,
  CalendarDays,
  CalendarX2,
  Clock,
  MapPin,
  Pencil,
  Trash2,
  UserCheck,
} from "lucide-react";
import { useCan, useVisibleTournaments } from "@/features/auth/useCan";
import { AccessDenied } from "@/components/common/AccessDenied";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { Panel } from "@/components/common/Panel";
import { StatusBadge } from "@/components/common/StatusBadge";
import { TeamCrest } from "@/components/common/TeamCrest";
import { FormField } from "@/components/common/FormField";
import { useActions } from "@/features/league/actions";
import { useLeague, useLookups } from "@/features/league/store";
import { useReferees } from "@/features/league/server-data";
import { fmtDate } from "@/features/league/labels";
import {
  eventsOpen,
  matchTransitionLabel,
  nextMatchStatuses,
  roundLabel,
} from "@/features/league/match-rules";
import type { MatchStatus, TeamRecord } from "@/features/league/types";
import { MatchEventsPanel } from "./MatchEventsPanel";
import { MatchSquadPanel } from "./MatchSquadPanel";
import { MatchFormDialog } from "./MatchFormDialog";
import { DeleteMatchDialog } from "./DeleteMatchDialog";

const doneLabel: Record<MatchStatus, string> = {
  programado: "Partido reprogramado",
  "en-vivo": "Partido en juego",
  descanso: "Descanso",
  finalizado: "Partido finalizado",
  suspendido: "Partido suspendido",
  cancelado: "Partido cancelado",
};

/** Centro de gestión del partido (misma composición que los perfiles existentes). */
export function MatchCenter({ matchId }: { matchId: string }) {
  const { matches, getMatch, getTeam } = useLeague();
  const { nameOf } = useReferees();
  const { setMatchStatus, setMatchNotes, setPenalties } = useActions();
  const { tournament } = useLookups();
  const navigate = useNavigate();
  const m = getMatch(matchId);
  const [editOpen, setEditOpen] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [notes, setNotes] = useState(m?.notes ?? "");
  const [pens, setPens] = useState({ home: "", away: "" });
  useEffect(() => setNotes(m?.notes ?? ""), [m?.notes]);
  useEffect(
    () => setPens({ home: String(m?.homePenalties ?? ""), away: String(m?.awayPenalties ?? "") }),
    [m?.homePenalties, m?.awayPenalties],
  );

  const canDo = useCan();
  const visible = useVisibleTournaments();
  if (m && !visible.some((x) => x.id === m.tournamentId))
    return <AccessDenied message="Este partido pertenece a un torneo que aún no es público." />;
  if (!m)
    return (
      <div className="mx-auto flex max-w-xl flex-col items-center py-20 text-center">
        <CalendarX2 className="h-12 w-12 text-muted-foreground" />
        <h1 className="mt-4 text-3xl font-bold uppercase">Partido no encontrado</h1>
        <p className="mt-1 text-sm text-muted-foreground">Puede que haya sido eliminado.</p>
        <Button asChild className="mt-6">
          <Link to="/partidos">
            <ArrowLeft /> Volver a partidos
          </Link>
        </Button>
      </div>
    );

  const t = tournament(m.tournamentId);
  const home = getTeam(m.homeId),
    away = getTeam(m.awayId);
  const hasScore = m.homeGoals !== undefined;
  const reschedulable = m.status === "programado" || m.status === "suspendido";
  const operate = canDo("match.operate", { match: m });
  const schedule = canDo("match.schedule");
  const referee = nameOf(m.refereeId);
  const showPenalties =
    operate &&
    m.stage === "eliminatoria" &&
    hasScore &&
    m.homeGoals === m.awayGoals &&
    eventsOpen(m);

  const changeStatus = async (to: MatchStatus) => {
    const res = await setMatchStatus(m.id, to);
    if (res.ok) toast.success(doneLabel[to], { description: `${home?.name} vs ${away?.name}` });
    else toast.error("No se pudo cambiar el estado", { description: res.error });
  };
  const savePens = async () => {
    const res = await setPenalties(m.id, Number(pens.home), Number(pens.away));
    if (res.ok) toast.success("Penales registrados");
    else toast.error("Penales no válidos", { description: res.error });
  };

  const side = (team: TeamRecord | undefined) => (
    <div className="flex min-w-0 flex-1 flex-col items-center gap-3 text-center">
      {team ? (
        <Link to="/equipos/$teamId" params={{ teamId: team.id }}>
          <TeamCrest team={team} size="xl" />
        </Link>
      ) : (
        <TeamCrest team={{ short: "—", color: "var(--muted)" }} size="xl" />
      )}
      <p className="w-full text-sm font-extrabold uppercase leading-tight sm:text-base lg:text-2xl">
        {team?.name ?? "Equipo eliminado"}
      </p>
    </div>
  );

  return (
    <div className="mx-auto max-w-7xl">
      <Link
        to="/partidos"
        className="mb-4 inline-flex items-center gap-1.5 text-sm text-muted-foreground hover:text-foreground"
      >
        <ArrowLeft className="h-4 w-4" /> Partidos
      </Link>

      <div className="relative mb-6 overflow-hidden rounded-3xl border border-border bg-hero p-6 md:p-8">
        <div className="pitch-lines absolute inset-0 opacity-50" />
        <div className="relative">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="flex min-w-0 items-center gap-2">
              <StatusBadge status={m.status} />
              {t ? (
                <Link
                  to="/torneos/$tournamentId"
                  params={{ tournamentId: t.id }}
                  className="truncate text-sm text-muted-foreground hover:text-foreground"
                >
                  {t.name} · {roundLabel(m, matches)}
                </Link>
              ) : (
                <span className="text-sm text-muted-foreground">{roundLabel(m, matches)}</span>
              )}
            </div>
            <div className="flex flex-wrap gap-2">
              {(operate ? nextMatchStatuses[m.status] : []).map((to) => (
                <Button
                  key={to}
                  variant={to === "en-vivo" || to === "finalizado" ? "default" : "outline"}
                  className={
                    to === "en-vivo" || to === "finalizado"
                      ? "font-bold"
                      : "border-border bg-card/60"
                  }
                  onClick={() => changeStatus(to)}
                >
                  {matchTransitionLabel(m.status, to)}
                </Button>
              ))}
              {reschedulable && schedule && (
                <Button
                  variant="outline"
                  className="border-border bg-card/60"
                  onClick={() => setEditOpen(true)}
                >
                  <Pencil /> Editar
                </Button>
              )}
              {schedule && (
                <Button
                  variant="outline"
                  className="border-border bg-card/60 text-destructive hover:text-destructive"
                  onClick={() => setConfirmDelete(true)}
                >
                  <Trash2 /> Eliminar
                </Button>
              )}
            </div>
          </div>

          <div className="mt-6 flex items-center gap-3 md:gap-6">
            {side(home)}
            <div className="shrink-0 text-center">
              <p className="font-display text-5xl font-extrabold tabular-nums md:text-7xl">
                {hasScore ? `${m.homeGoals} - ${m.awayGoals}` : "vs"}
              </p>
              {m.homePenalties !== undefined && m.awayPenalties !== undefined && (
                <p className="mt-1 text-sm text-muted-foreground">
                  Penales {m.homePenalties} - {m.awayPenalties}
                </p>
              )}
            </div>
            {side(away)}
          </div>

          <div className="mt-6 flex flex-wrap justify-center gap-x-5 gap-y-1 text-sm text-muted-foreground">
            <span className="flex items-center gap-1.5">
              <CalendarDays className="h-4 w-4" />
              {fmtDate(m.date)}
            </span>
            <span className="flex items-center gap-1.5">
              <Clock className="h-4 w-4" />
              {m.time}
            </span>
            <span className="flex items-center gap-1.5">
              <MapPin className="h-4 w-4" />
              {m.venue || "Sede por definir"}
            </span>
            <span className="flex items-center gap-1.5">
              <UserCheck className="h-4 w-4" />
              {referee ? `Árbitro: ${referee}` : "Árbitro sin asignar"}
            </span>
          </div>
        </div>
      </div>

      <div className="grid gap-6 lg:grid-cols-3">
        <div className="min-w-0 space-y-6">
          {showPenalties && (
            <Panel title="Penales">
              <p className="mb-3 text-xs text-muted-foreground">
                Eliminatoria empatada: registra la tanda para poder finalizar.
              </p>
              <div className="grid grid-cols-2 gap-3">
                <FormField label={home?.short ?? "Local"} htmlFor="pen-h">
                  <Input
                    id="pen-h"
                    type="number"
                    inputMode="numeric"
                    min={0}
                    value={pens.home}
                    onChange={(e) => setPens((p) => ({ ...p, home: e.target.value }))}
                  />
                </FormField>
                <FormField label={away?.short ?? "Visita"} htmlFor="pen-a">
                  <Input
                    id="pen-a"
                    type="number"
                    inputMode="numeric"
                    min={0}
                    value={pens.away}
                    onChange={(e) => setPens((p) => ({ ...p, away: e.target.value }))}
                  />
                </FormField>
              </div>
              <Button className="mt-3 w-full font-bold" onClick={savePens}>
                Guardar penales
              </Button>
            </Panel>
          )}
          {canDo("notes.view") && (
            <Panel title="Observaciones">
              <Textarea
                rows={4}
                value={notes}
                readOnly={!operate}
                onChange={(e) => setNotes(e.target.value)}
                placeholder={operate ? "Incidencias, árbitro, clima…" : "Sin observaciones."}
                aria-label="Observaciones del partido"
              />
              {operate && (
                <div className="mt-3 flex items-center justify-between gap-2">
                  <span className="text-xs text-muted-foreground">{notes.length}/500</span>
                  <Button
                    size="sm"
                    className="font-bold"
                    disabled={notes.trim() === m.notes}
                    onClick={async () => {
                      const res = await setMatchNotes(m.id, notes);
                      if (res.ok) toast.success("Observaciones guardadas");
                      else toast.error("No se pudo guardar", { description: res.error });
                    }}
                  >
                    Guardar
                  </Button>
                </div>
              )}
            </Panel>
          )}
        </div>
        <div className="min-w-0 space-y-6 lg:col-span-2">
          <MatchEventsPanel match={m} />
          <MatchSquadPanel match={m} />
        </div>
      </div>

      <MatchFormDialog open={editOpen} onOpenChange={setEditOpen} match={m} />
      <DeleteMatchDialog
        match={confirmDelete ? m : null}
        onOpenChange={setConfirmDelete}
        onDeleted={() => navigate({ to: "/partidos" })}
      />
    </div>
  );
}
