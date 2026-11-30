import { useState } from "react";
import { Link, useNavigate } from "@tanstack/react-router";
import { ArrowLeft, CalendarDays, Pencil, ShieldOff, Trash2, User } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Panel } from "@/components/common/Panel";
import { StatCard } from "@/components/common/StatCard";
import { TeamCrest } from "@/components/common/TeamCrest";
import { Goal, Swords, Handshake, ThumbsDown } from "lucide-react";
import { useLeague } from "@/features/league/store";
import { rosterOf, statsOf } from "@/features/league/selectors";
import { ALL_SCOPE, isBusy, useStatsData } from "@/features/league/server-data";
import { ServerNotice } from "@/components/common/ServerNotice";
import { positionLabel } from "@/features/league/types";
import { TeamStatusBadge } from "./TeamStatusBadge";
import { formatLongDate } from "./TeamCard";
import { TeamFormDialog } from "./TeamFormDialog";
import { DeleteTeamDialog } from "./DeleteTeamDialog";
import { useCan } from "@/features/auth/useCan";

export function TeamProfile({ teamId }: { teamId: string }) {
  const { getTeam, players } = useLeague();
  const data = useStatsData(ALL_SCOPE);
  const navigate = useNavigate();
  const canDo = useCan();
  const team = getTeam(teamId);
  const [editOpen, setEditOpen] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);

  if (!team)
    return (
      <div className="mx-auto flex max-w-xl flex-col items-center py-20 text-center">
        <ShieldOff className="h-12 w-12 text-muted-foreground" />
        <h1 className="mt-4 text-3xl font-bold uppercase">Equipo no encontrado</h1>
        <p className="mt-1 text-sm text-muted-foreground">Puede que haya sido eliminado.</p>
        <Button asChild className="mt-6">
          <Link to="/equipos">
            <ArrowLeft /> Volver a equipos
          </Link>
        </Button>
      </div>
    );

  const ok = !isBusy(data);
  // El servidor omite a los equipos sin partidos finalizados.
  const none = { pj: 0, g: 0, e: 0, p: 0, gf: 0, gc: 0, dg: 0, winRate: 0 };
  const s = data.teams.find((r) => r.teamId === team.id) ?? none;
  const roster = rosterOf(players, team.id);
  const stats = data.players;
  const dg = s.dg;

  return (
    <div className="mx-auto max-w-7xl">
      <Link
        to="/equipos"
        className="mb-4 inline-flex items-center gap-1.5 text-sm text-muted-foreground hover:text-foreground"
      >
        <ArrowLeft className="h-4 w-4" /> Equipos
      </Link>

      <div className="relative mb-6 overflow-hidden rounded-3xl border border-border bg-hero p-6 md:p-8">
        <div className="pitch-lines absolute inset-0 opacity-50" />
        <div className="absolute inset-x-0 top-0 h-1.5" style={{ background: team.color }} />
        <div className="relative flex flex-col gap-5 md:flex-row md:items-center">
          <TeamCrest team={team} size="xl" />
          <div className="flex-1">
            <TeamStatusBadge status={team.status} />
            <h1 className="mt-2 text-4xl font-extrabold uppercase md:text-5xl">{team.name}</h1>
            <div className="mt-2 flex flex-wrap gap-x-5 gap-y-1 text-sm text-muted-foreground">
              <span className="flex items-center gap-1.5">
                <User className="h-4 w-4" />
                {team.coach || "Sin entrenador"}
              </span>
              <span className="flex items-center gap-1.5">
                <CalendarDays className="h-4 w-4" />
                Desde {formatLongDate(team.createdAt)}
              </span>
            </div>
          </div>
          <div className="flex gap-2">
            {canDo("team.edit", { teamId: team.id }) && (
              <Button
                variant="outline"
                className="border-border bg-card/60"
                onClick={() => setEditOpen(true)}
              >
                <Pencil /> Editar
              </Button>
            )}
            {canDo("team.delete", { teamId: team.id }) && (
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
      </div>

      {data.error && <ServerNotice state={data} />}
      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <StatCard label="Partidos jugados" value={ok ? s.pj : "—"} icon={Swords} />
        <StatCard
          label="Victorias"
          value={ok ? s.g : "—"}
          {...(ok ? { delta: `${s.winRate}% de efectividad` } : {})}
          icon={Goal}
          tone="secondary"
        />
        <StatCard label="Empates" value={ok ? s.e : "—"} icon={Handshake} />
        <StatCard label="Derrotas" value={ok ? s.p : "—"} icon={ThumbsDown} tone="secondary" />
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <div className="space-y-6">
          <Panel title="Información general">
            <p className="text-sm leading-relaxed text-muted-foreground">
              {team.description || "Sin descripción."}
            </p>
            <dl className="mt-4 space-y-2 text-sm">
              <Row k="Código" v={team.short} />
              <Row k="Entrenador" v={team.coach || "—"} />
              <Row
                k="Color"
                v={
                  <span
                    className="inline-block h-4 w-8 rounded"
                    style={{ background: team.color }}
                  />
                }
              />
            </dl>
          </Panel>
          <Panel title="Goles">
            <div className="grid grid-cols-3 text-center">
              <div>
                <p className="font-display text-3xl font-extrabold text-primary">
                  {ok ? s.gf : "—"}
                </p>
                <p className="text-xs text-muted-foreground">A favor</p>
              </div>
              <div>
                <p className="font-display text-3xl font-extrabold text-secondary">
                  {ok ? s.gc : "—"}
                </p>
                <p className="text-xs text-muted-foreground">En contra</p>
              </div>
              <div>
                <p className="font-display text-3xl font-extrabold">
                  {!ok ? "—" : dg > 0 ? `+${dg}` : dg}
                </p>
                <p className="text-xs text-muted-foreground">Diferencia</p>
              </div>
            </div>
          </Panel>
        </div>
        <Panel title={`Plantilla (${roster.length})`} className="lg:col-span-2">
          {roster.length === 0 ? (
            <p className="py-10 text-center text-sm text-muted-foreground">
              Este equipo aún no tiene jugadores registrados.
            </p>
          ) : (
            <div className="grid gap-2 sm:grid-cols-2">
              {roster.map((p) => (
                <Link
                  key={p.id}
                  to="/jugadores/$playerId"
                  params={{ playerId: p.id }}
                  className="flex items-center gap-3 rounded-xl bg-surface/50 p-3"
                >
                  <span className="grid h-10 w-10 place-items-center rounded-lg bg-background font-display text-lg font-extrabold text-primary">
                    {p.number}
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-semibold">
                      {p.firstName} {p.lastName}
                    </p>
                    <p className="text-xs text-muted-foreground">{positionLabel[p.position]}</p>
                  </div>
                  <span className="text-xs text-muted-foreground">
                    <span className="font-display text-base font-bold text-foreground">
                      {ok ? statsOf(stats, p.id).goals : "—"}
                    </span>{" "}
                    goles
                  </span>
                </Link>
              ))}
            </div>
          )}
        </Panel>
      </div>

      <TeamFormDialog open={editOpen} onOpenChange={setEditOpen} team={team} />
      <DeleteTeamDialog
        team={confirmDelete ? team : null}
        onOpenChange={setConfirmDelete}
        onDeleted={() => navigate({ to: "/equipos" })}
      />
    </div>
  );
}

function Row({ k, v }: { k: string; v: React.ReactNode }) {
  return (
    <div className="flex items-center justify-between border-b border-border pb-2 last:border-0">
      <dt className="text-muted-foreground">{k}</dt>
      <dd className="font-semibold">{v}</dd>
    </div>
  );
}
