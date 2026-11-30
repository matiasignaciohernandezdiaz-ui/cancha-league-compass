import { useState } from "react";
import { Link, useNavigate } from "@tanstack/react-router";
import {
  ArrowLeft,
  CalendarDays,
  Flag,
  Footprints,
  Goal,
  Pencil,
  Shirt,
  Swords,
  Trash2,
  UserX,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Panel } from "@/components/common/Panel";
import { StatCard } from "@/components/common/StatCard";
import { TeamCrest } from "@/components/common/TeamCrest";
import { MatchRow } from "@/components/dashboard/MatchRow";
import { useLeague } from "@/features/league/store";
import { playerEvents, statsOf } from "@/features/league/selectors";
import { eventTypeLabel, historyStatuses } from "@/features/league/match-rules";
import {
  ALL_SCOPE,
  isBusy,
  useEventsOf,
  useSanctionRecords,
  useStatsData,
  useVisibleFines,
} from "@/features/league/server-data";
import { ServerNotice } from "@/components/common/ServerNotice";
import { FineList, SanctionList } from "@/features/discipline/DisciplineLists";
import type { MatchEvent } from "@/features/league/types";

/** Texto breve del evento desde el punto de vista del jugador. */
const eventSummary = (e: MatchEvent, playerId: string) =>
  e.assistPlayerId === playerId
    ? "Asistencia"
    : e.playerInId === playerId
      ? "Ingresa"
      : e.type === "sustitucion"
        ? "Sale"
        : eventTypeLabel[e.type];
import { fmtDate } from "@/features/league/labels";
import { positionLabel } from "@/features/league/types";
import { PlayerAvatar, PlayerStatusBadge } from "./PlayerBits";
import { ageLabel } from "../age";
import { PlayerFormDialog } from "./PlayerFormDialog";
import { DeletePlayerDialog } from "./DeletePlayerDialog";
import { useCan, useVisibleMatches } from "@/features/auth/useCan";

// Misma composición que el perfil de equipo (TeamProfile).
export function PlayerProfile({ playerId }: { playerId: string }) {
  const { players, getTeam } = useLeague();
  const matches = useVisibleMatches();
  const navigate = useNavigate();
  const canDo = useCan();
  const statsData = useStatsData(ALL_SCOPE);
  const sanctionData = useSanctionRecords(ALL_SCOPE, playerId);
  const fineData = useVisibleFines();
  const player = players.find((p) => p.id === playerId);
  const history = matches
    .filter((m) => m.homeSquad.includes(playerId) || m.awaySquad.includes(playerId))
    .sort((a, b) => (b.date + b.time).localeCompare(a.date + a.time))
    .slice(0, 8);
  const historyEvents = useEventsOf(
    history.filter((m) => historyStatuses.includes(m.status)).map((m) => m.id),
  );
  const [editOpen, setEditOpen] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);

  if (!player)
    return (
      <div className="mx-auto flex max-w-xl flex-col items-center py-20 text-center">
        <UserX className="h-12 w-12 text-muted-foreground" />
        <h1 className="mt-4 text-3xl font-bold uppercase">Jugador no encontrado</h1>
        <p className="mt-1 text-sm text-muted-foreground">Puede que haya sido eliminado.</p>
        <Button asChild className="mt-6">
          <Link to="/jugadores">
            <ArrowLeft /> Volver a jugadores
          </Link>
        </Button>
      </div>
    );

  const team = getTeam(player.teamId);
  const showPersonal = canDo("personal.view", { teamId: player.teamId });
  const ok = !isBusy(statsData);
  const s = statsOf(statsData.players, player.id);
  const myEvents = playerEvents(historyEvents.events, player.id);

  return (
    <div className="mx-auto max-w-7xl">
      <Link
        to="/jugadores"
        className="mb-4 inline-flex items-center gap-1.5 text-sm text-muted-foreground hover:text-foreground"
      >
        <ArrowLeft className="h-4 w-4" /> Jugadores
      </Link>

      <div className="relative mb-6 overflow-hidden rounded-3xl border border-border bg-hero p-6 md:p-8">
        <div className="pitch-lines absolute inset-0 opacity-50" />
        <div
          className="absolute inset-x-0 top-0 h-1.5"
          style={{ background: team?.color ?? "var(--border)" }}
        />
        <div className="relative flex flex-col gap-5 md:flex-row md:items-center">
          <PlayerAvatar player={player} team={team} size="xl" />
          <div className="flex-1">
            <PlayerStatusBadge status={player.status} />
            <h1 className="mt-2 text-4xl font-extrabold uppercase md:text-5xl">
              {player.firstName} {player.lastName}
            </h1>
            <div className="mt-2 flex flex-wrap gap-x-5 gap-y-1 text-sm text-muted-foreground">
              <span className="flex items-center gap-1.5">
                <Shirt className="h-4 w-4" />#{player.number} · {positionLabel[player.position]}
              </span>
              <span className="flex items-center gap-1.5">
                <Flag className="h-4 w-4" />
                {player.nationality || "Sin nacionalidad"}
              </span>
              {showPersonal && (
                <span className="flex items-center gap-1.5">
                  <CalendarDays className="h-4 w-4" />
                  {ageLabel(player.birthDate)}
                </span>
              )}
            </div>
          </div>
          <div className="flex gap-2">
            {canDo("player.edit", { teamId: player.teamId }) && (
              <Button
                variant="outline"
                className="border-border bg-card/60"
                onClick={() => setEditOpen(true)}
              >
                <Pencil /> Editar
              </Button>
            )}
            {canDo("player.delete", { teamId: player.teamId }) && (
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

      {statsData.error && <ServerNotice state={statsData} />}
      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <StatCard label="Partidos jugados" value={ok ? s.matches : "—"} icon={Swords} />
        <StatCard
          label="Goles"
          value={ok ? s.goals : "—"}
          {...(s.matches ? { delta: `${(s.goals / s.matches).toFixed(2)} por partido` } : {})}
          icon={Goal}
          tone="secondary"
        />
        <StatCard label="Asistencias" value={ok ? s.assists : "—"} icon={Footprints} />
        <StatCard
          label="Tarjetas"
          value={ok ? s.yellow + s.red : "—"}
          {...(ok ? { delta: `${s.yellow} amarillas · ${s.red} rojas` } : {})}
          icon={Flag}
          tone="secondary"
        />
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <div className="space-y-6">
          <Panel title="Datos personales">
            <dl className="space-y-2 text-sm">
              <Row k="Nombre" v={`${player.firstName} ${player.lastName}`} />
              {showPersonal && <Row k="Nacimiento" v={fmtDate(player.birthDate)} />}
              {showPersonal && <Row k="Edad" v={ageLabel(player.birthDate)} />}
              <Row k="Nacionalidad" v={player.nationality || "—"} />
              <Row k="Posición" v={positionLabel[player.position]} />
              <Row k="Dorsal" v={player.number} />
            </dl>
          </Panel>
          <Panel title="Equipo actual">
            {team ? (
              <Link
                to="/equipos/$teamId"
                params={{ teamId: team.id }}
                className="flex items-center gap-3 rounded-xl bg-surface/50 p-3"
              >
                <TeamCrest team={team} size="md" />
                <div className="min-w-0 flex-1">
                  <p className="truncate text-sm font-semibold">{team.name}</p>
                  <p className="text-xs text-muted-foreground">{team.coach || "Sin entrenador"}</p>
                </div>
              </Link>
            ) : (
              <p className="py-10 text-center text-sm text-muted-foreground">Sin equipo.</p>
            )}
          </Panel>
          <Panel title="Disciplina">
            <div className="grid grid-cols-2 text-center">
              <div>
                <p className="font-display text-3xl font-extrabold text-warning">
                  {ok ? s.yellow : "—"}
                </p>
                <p className="text-xs text-muted-foreground">Amarillas</p>
              </div>
              <div>
                <p className="font-display text-3xl font-extrabold text-destructive">
                  {ok ? s.red : "—"}
                </p>
                <p className="text-xs text-muted-foreground">Rojas</p>
              </div>
            </div>
            <div className="mt-4 space-y-4">
              {isBusy(sanctionData) ? (
                <ServerNotice state={sanctionData} />
              ) : (
                <SanctionList records={sanctionData.records} empty="Sin sanciones." />
              )}
              {canDo("fines.view", { teamId: player.teamId }) &&
                (isBusy(fineData) ? (
                  <ServerNotice state={fineData} />
                ) : (
                  <FineList
                    fines={fineData.fines.filter((f) => f.playerId === player.id)}
                    empty="Sin multas."
                  />
                ))}
            </div>
          </Panel>
        </div>
        <Panel title="Historial" className="min-w-0 lg:col-span-2">
          {history.length === 0 ? (
            <p className="py-10 text-center text-sm text-muted-foreground">
              Aún no ha sido convocado a ningún partido.
            </p>
          ) : (
            <div className="space-y-3">
              <ServerNotice state={historyEvents} />
              {history.map((m) => {
                const own = myEvents.filter((e) => e.matchId === m.id);
                return (
                  <Link
                    key={m.id}
                    to="/partidos/$matchId"
                    params={{ matchId: m.id }}
                    className="block"
                  >
                    <MatchRow match={m} />
                    {own.length > 0 && (
                      <p className="mt-1.5 px-1 text-xs text-muted-foreground">
                        {own.map((e) => `${e.minute}' ${eventSummary(e, player.id)}`).join(" · ")}
                      </p>
                    )}
                  </Link>
                );
              })}
            </div>
          )}
        </Panel>
      </div>
      <PlayerFormDialog open={editOpen} onOpenChange={setEditOpen} player={player} />
      <DeletePlayerDialog
        player={confirmDelete ? player : null}
        onOpenChange={setConfirmDelete}
        onDeleted={() => navigate({ to: "/jugadores" })}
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
