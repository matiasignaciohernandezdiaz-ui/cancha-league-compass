import { useMemo, useState } from "react";
import { Link, useNavigate } from "@tanstack/react-router";
import {
  ArrowLeft,
  CalendarDays,
  Goal,
  Layers,
  Pencil,
  Shield,
  Swords,
  Trash2,
  Trophy,
  X,
} from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Panel } from "@/components/common/Panel";
import { StatCard } from "@/components/common/StatCard";
import { TeamCrest } from "@/components/common/TeamCrest";
import { TournamentStandings } from "@/features/standings/TournamentStandings";
import { MatchLink } from "@/features/matches/components/MatchLink";
import { MatchFormDialog } from "@/features/matches/components/MatchFormDialog";
import { useLeague, useLookups } from "@/features/league/store";
import { leaders, rosterOf, tournamentMatches, tournamentStats } from "@/features/league/selectors";
import { isBusy, useMatchesAvailable, useStatsData } from "@/features/league/server-data";
import { ServerNotice } from "@/components/common/ServerNotice";
import { LeaderList } from "@/features/stats/LeaderList";
import { championOf } from "@/features/league/fixtures";
import { roundLabel } from "@/features/league/match-rules";
import { GroupsEditor } from "./GroupsEditor";
import { fmtDate, formatLabel, tournamentStatus } from "@/features/league/labels";
import {
  formatRuleError,
  formatRules,
  inscriptionsOpen,
  nextStatuses,
  transitionDone,
  transitionLabel,
} from "@/features/league/tournament-rules";
import type { TournamentStatus } from "@/features/league/types";
import { TournamentBadge, TournamentStatusBadge } from "./TournamentBits";
import { TournamentFormDialog } from "./TournamentFormDialog";
import { DeleteTournamentDialog } from "./DeleteTournamentDialog";
import { useCan } from "@/features/auth/useCan";
import { AccessDenied } from "@/components/common/AccessDenied";

// Misma composición que el perfil de equipo (TeamProfile).
export function TournamentProfile({ tournamentId }: { tournamentId: string }) {
  const league = useLeague();
  const {
    tournaments,
    teams,
    players,
    matches,
    getTeam,
    setInscription,
    setTournamentStatus,
    generateTournamentSchedule,
    generateTournamentNextRound,
  } = league;
  const [matchFormOpen, setMatchFormOpen] = useState(false);
  const { season } = useLookups();
  const navigate = useNavigate();
  const [editOpen, setEditOpen] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [toEnroll, setToEnroll] = useState("");
  const t = tournaments.find((x) => x.id === tournamentId);
  const canDo = useCan();
  const data = useStatsData(useMemo(() => ({ tournamentId, seasonId: "todas" }), [tournamentId]));
  const local = useMatchesAvailable();
  const manage = canDo("competition.manage");
  const schedule = canDo("match.schedule");

  if (t && !canDo("tournament.viewDraft") && t.status === "borrador")
    return <AccessDenied message="Este torneo aún es un borrador y no es público." />;
  if (!t)
    return (
      <div className="mx-auto flex max-w-xl flex-col items-center py-20 text-center">
        <Trophy className="h-12 w-12 text-muted-foreground" />
        <h1 className="mt-4 text-3xl font-bold uppercase">Torneo no encontrado</h1>
        <p className="mt-1 text-sm text-muted-foreground">Puede que haya sido eliminado.</p>
        <Button asChild className="mt-6">
          <Link to="/torneos">
            <ArrowLeft /> Volver a torneos
          </Link>
        </Button>
      </div>
    );

  const s = tournamentStats(matches, t.id);
  const ok = !isBusy(data);
  const draws = local ? s.draws : data.teams.reduce((n, r) => n + r.e, 0) / 2;
  const own = tournamentMatches(matches, t.id);
  const open = inscriptionsOpen(t) && manage;
  const enrolled = t.teamIds.map((id) => getTeam(id)).filter((x) => x !== undefined);
  const available = teams.filter((x) => !t.teamIds.includes(x.id));
  const enrolledPlayers = t.teamIds.reduce((n, id) => n + rosterOf(players, id).length, 0);
  const rule = formatRuleError(t);
  const initialStage =
    t.format === "liga" ? "liga" : t.format === "grupos" ? "grupo" : "eliminatoria";
  const hasInitialSchedule = own.some((m) => m.stage === initialStage);
  const ko = own.filter((m) => m.stage === "eliminatoria");
  const canAdvance =
    t.format !== "liga" &&
    hasInitialSchedule &&
    !championOf(t, matches) &&
    (t.format === "grupos" ? true : ko.length > 0);
  const showGroupsEditor =
    t.format === "grupos" &&
    !own.some((m) => m.stage === "grupo") &&
    t.status !== "finalizado" &&
    t.status !== "archivado";

  const generate = () => {
    const res = generateTournamentSchedule(t.id);
    if (res.ok)
      toast.success("Calendario generado", { description: `${res.count} partidos programados` });
    else toast.error("No se pudo generar", { description: res.error });
  };
  const advance = () => {
    const res = generateTournamentNextRound(t.id);
    if (res.ok)
      toast.success("Ronda generada", { description: `${res.count} partidos programados` });
    else toast.error("Aún no se puede avanzar", { description: res.error });
  };

  const changeStatus = (to: TournamentStatus) => {
    const res = setTournamentStatus(t.id, to);
    if (res.ok) toast.success(transitionDone[to], { description: t.name });
    else toast.error("No se pudo cambiar el estado", { description: res.error });
  };
  const enroll = (teamId: string, on: boolean) => {
    const res = setInscription(t.id, teamId, on);
    const name = getTeam(teamId)?.name ?? "";
    if (res.ok) {
      toast.success(on ? "Equipo inscrito" : "Equipo retirado", { description: name });
      setToEnroll("");
    } else
      toast.error(on ? "No se pudo inscribir" : "No se pudo retirar", { description: res.error });
  };

  return (
    <div className="mx-auto max-w-7xl">
      <Link
        to="/torneos"
        className="mb-4 inline-flex items-center gap-1.5 text-sm text-muted-foreground hover:text-foreground"
      >
        <ArrowLeft className="h-4 w-4" /> Torneos
      </Link>
      <div className="relative mb-6 overflow-hidden rounded-3xl border border-border bg-hero p-6 md:p-8">
        <div className="pitch-lines absolute inset-0 opacity-50" />
        <div className="relative flex flex-col gap-5 md:flex-row md:items-center">
          <TournamentBadge tournament={t} size="xl" />
          <div className="flex-1">
            <TournamentStatusBadge status={t.status} />
            <h1 className="mt-2 text-4xl font-extrabold uppercase md:text-5xl">{t.name}</h1>
            <div className="mt-2 flex flex-wrap gap-x-5 gap-y-1 text-sm text-muted-foreground">
              <span className="flex items-center gap-1.5">
                <Layers className="h-4 w-4" />
                {formatLabel[t.format]}
              </span>
              <span className="flex items-center gap-1.5">
                <CalendarDays className="h-4 w-4" />
                {fmtDate(t.startDate)} – {fmtDate(t.endDate)}
              </span>
            </div>
          </div>
          {manage && (
            <div className="flex flex-wrap gap-2">
              {nextStatuses[t.status].map((to) => (
                <Button
                  key={to}
                  variant={to === "en-curso" ? "default" : "outline"}
                  className={to === "en-curso" ? "font-bold" : "border-border bg-card/60"}
                  onClick={() => changeStatus(to)}
                >
                  {transitionLabel(t.status, to)}
                </Button>
              ))}
              <Button
                variant="outline"
                className="border-border bg-card/60"
                onClick={() => setEditOpen(true)}
              >
                <Pencil /> Editar
              </Button>
              <Button
                variant="outline"
                className="border-border bg-card/60 text-destructive hover:text-destructive"
                onClick={() => setConfirmDelete(true)}
              >
                <Trash2 /> Eliminar
              </Button>
            </div>
          )}
        </div>
      </div>
      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <StatCard
          label="Equipos inscritos"
          value={t.teamIds.length}
          delta={`${enrolledPlayers} jugadores`}
          icon={Shield}
        />
        <StatCard
          label="Partidos jugados"
          value={ok ? data.played : "—"}
          {...(local ? { delta: `${s.pending} pendientes de ${s.total}` } : {})}
          icon={Swords}
          tone="secondary"
        />
        <StatCard
          label="Goles"
          value={ok ? data.goals : "—"}
          {...(ok && data.played
            ? { delta: `${(data.goals / data.played).toFixed(2)} por partido` }
            : {})}
          icon={Goal}
        />
        <StatCard
          label="Empates"
          value={ok ? draws : "—"}
          {...(local ? { delta: `Local ${s.homeWins} · Visita ${s.awayWins}` } : {})}
          icon={Trophy}
          tone="secondary"
        />
      </div>
      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <div className="min-w-0 space-y-6">
          <Panel title="Información general">
            <p className="text-sm leading-relaxed text-muted-foreground">
              {t.description || "Sin descripción."}
            </p>
            <dl className="mt-4 space-y-2 text-sm">
              <Row k="Temporada" v={season(t.seasonId)?.name ?? "—"} />
              <Row k="Formato" v={formatLabel[t.format]} />
              {t.format === "grupos" && (
                <Row k="Grupos" v={`${t.groupCount} · ${t.qualifiersPerGroup} clasifican`} />
              )}
              <Row k="Inicio" v={fmtDate(t.startDate)} />
              <Row k="Término" v={fmtDate(t.endDate)} />
            </dl>
            <p className="mt-4 text-xs leading-relaxed text-muted-foreground">{formatRules(t)}</p>
            {open && rule && <p className="mt-2 text-xs font-medium text-warning">{rule}</p>}
          </Panel>
          <Panel title="Estadísticas">
            <dl className="space-y-2 text-sm">
              <Row k="Victorias locales" v={local ? s.homeWins : "—"} />
              <Row k="Empates" v={ok ? draws : "—"} />
              <Row k="Victorias visitantes" v={local ? s.awayWins : "—"} />
              <Row
                k="Mayor goleada"
                v={
                  s.biggestWin
                    ? `${getTeam(s.biggestWin.homeId)?.short ?? "—"} ${s.biggestWin.homeGoals}-${s.biggestWin.awayGoals} ${getTeam(s.biggestWin.awayId)?.short ?? "—"}`
                    : "—"
                }
              />
            </dl>
          </Panel>
          <Panel title="Goleadores">
            {ok ? (
              <LeaderList
                rows={leaders(players, data.players, "goals", 5)}
                empty="Aún no hay goles en partidos finalizados."
              />
            ) : (
              <ServerNotice state={data} />
            )}
          </Panel>
        </div>

        <div className="min-w-0 space-y-6 lg:col-span-2">
          <Panel title={`Inscripciones (${enrolled.length})`}>
            {open && available.length > 0 && (
              <div className="mb-4 flex flex-col gap-2 sm:flex-row">
                <Select value={toEnroll} onValueChange={setToEnroll}>
                  <SelectTrigger className="sm:flex-1" aria-label="Equipo a inscribir">
                    <SelectValue placeholder="Selecciona un equipo para inscribir" />
                  </SelectTrigger>
                  <SelectContent>
                    {available.map((x) => (
                      <SelectItem key={x.id} value={x.id}>
                        {x.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                <Button
                  className="font-bold"
                  disabled={!toEnroll}
                  onClick={() => enroll(toEnroll, true)}
                >
                  Inscribir
                </Button>
              </div>
            )}
            {!inscriptionsOpen(t) && (
              <p className="mb-4 text-xs text-muted-foreground">
                Inscripciones cerradas: el torneo está{" "}
                {tournamentStatus[t.status].label.toLowerCase()}.
              </p>
            )}
            {enrolled.length === 0 ? (
              <p className="py-10 text-center text-sm text-muted-foreground">
                Aún no hay equipos inscritos.
              </p>
            ) : (
              <div className="grid gap-2 sm:grid-cols-2">
                {enrolled.map((team) => (
                  <div
                    key={team.id}
                    className="flex items-center gap-3 rounded-xl bg-surface/50 p-3"
                  >
                    <Link
                      to="/equipos/$teamId"
                      params={{ teamId: team.id }}
                      className="flex min-w-0 flex-1 items-center gap-3"
                    >
                      <TeamCrest team={team} size="md" />
                      <div className="min-w-0">
                        <p className="truncate text-sm font-semibold">{team.name}</p>
                        <p className="text-xs text-muted-foreground">
                          {rosterOf(players, team.id).length} jugadores
                        </p>
                      </div>
                    </Link>
                    {open && (
                      <Button
                        size="icon"
                        variant="ghost"
                        className="h-8 w-8 text-destructive hover:text-destructive"
                        onClick={() => enroll(team.id, false)}
                        aria-label={`Retirar ${team.name}`}
                      >
                        <X />
                      </Button>
                    )}
                  </div>
                ))}
              </div>
            )}
          </Panel>

          {showGroupsEditor && manage && (
            <Panel title="Grupos">
              <GroupsEditor tournament={t} />
            </Panel>
          )}

          <Panel title={t.format === "eliminacion" ? "Llaves" : "Clasificación"}>
            <TournamentStandings tournament={t} />
          </Panel>

          <Panel
            title={`Partidos (${own.length})`}
            action={
              local && t.status === "en-curso" && schedule ? (
                <div className="flex flex-wrap justify-end gap-2">
                  {!hasInitialSchedule && (
                    <Button size="sm" className="font-bold" onClick={generate}>
                      Generar calendario
                    </Button>
                  )}
                  {canAdvance && (
                    <Button size="sm" className="font-bold" onClick={advance}>
                      {t.format === "grupos" && !own.some((m) => m.stage === "eliminatoria")
                        ? "Generar cruces"
                        : "Siguiente ronda"}
                    </Button>
                  )}
                  <Button
                    size="sm"
                    variant="outline"
                    className="border-border"
                    onClick={() => setMatchFormOpen(true)}
                  >
                    Programar
                  </Button>
                </div>
              ) : undefined
            }
          >
            {own.length === 0 ? (
              <p className="py-10 text-center text-sm text-muted-foreground">
                {!local
                  ? "Los partidos aún no están disponibles."
                  : t.status === "en-curso"
                    ? "Genera el calendario o programa partidos manualmente."
                    : "Activa el torneo para programar sus partidos."}
              </p>
            ) : (
              <div className="grid gap-3 sm:grid-cols-2">
                {own.map((m) => (
                  <MatchLink key={m.id} match={m} caption={roundLabel(m, matches)} />
                ))}
              </div>
            )}
          </Panel>
        </div>
      </div>
      <MatchFormDialog
        open={matchFormOpen}
        onOpenChange={setMatchFormOpen}
        defaultTournamentId={t.id}
      />{" "}
      <TournamentFormDialog open={editOpen} onOpenChange={setEditOpen} tournament={t} />
      <DeleteTournamentDialog
        tournament={confirmDelete ? t : null}
        onOpenChange={setConfirmDelete}
        onDeleted={() => navigate({ to: "/torneos" })}
      />
    </div>
  );
}

function Row({ k, v }: { k: string; v: React.ReactNode }) {
  return (
    <div className="flex items-center justify-between gap-3 border-b border-border pb-2 last:border-0">
      <dt className="text-muted-foreground">{k}</dt>
      <dd className="text-right font-semibold">{v}</dd>
    </div>
  );
}
