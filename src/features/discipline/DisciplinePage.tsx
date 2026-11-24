import { useMemo, useState } from "react";
import { Link } from "@tanstack/react-router";
import { Ban, Gavel, Plus, Receipt, Square } from "lucide-react";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/common/PageHeader";
import { Panel } from "@/components/common/Panel";
import { StatCard } from "@/components/common/StatCard";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import {
  scopeMatches,
  statsByPlayer,
  statsOf,
  teamPerformance,
  type StatsScope,
} from "@/features/league/selectors";
import {
  autoSanctions,
  formatCLP,
  manualRecords,
  sanctionProgress,
  YELLOW_LIMIT,
} from "@/features/league/discipline-rules";
import { ScopeFilter } from "@/features/stats/ScopeFilter";
import { SanctionList, FineList } from "./DisciplineLists";
import { SanctionFormDialog } from "./SanctionFormDialog";
import { FineFormDialog } from "./FineFormDialog";
import { useCan, useVisibleTournaments } from "@/features/auth/useCan";

const th = "p-3 text-center";

/** Módulo Disciplina: tarjetas (desde eventos), sanciones automáticas/manuales y multas. */
export function DisciplinePage() {
  const { tournaments, teams, players, matches, events, sanctions, fines, getTeam } = useLeague();
  const [scope, setScope] = useState<StatsScope>({ tournamentId: "todos", seasonId: "todas" });
  const [sanctionOpen, setSanctionOpen] = useState(false);
  const [fineOpen, setFineOpen] = useState(false);
  const canDo = useCan();
  const visibleIds = new Set(useVisibleTournaments().map((t) => t.id));
  const manage = canDo("discipline.manage");
  // Multas: información privada; cada usuario ve solo las que su rol permite (delegado: su equipo).
  const fineTeam = (f: (typeof fines)[number]) =>
    f.teamId ?? players.find((p) => p.id === f.playerId)?.teamId;
  const visibleFines = fines.filter((f) => canDo("fines.view", { teamId: fineTeam(f) }));
  const showFines =
    manage || visibleFines.length > 0 || teams.some((t) => canDo("fines.view", { teamId: t.id }));

  const scoped = useMemo(
    () => scopeMatches(matches, tournaments, scope),
    [matches, tournaments, scope],
  );
  const stats = useMemo(() => statsByPlayer(scoped, events), [scoped, events]);
  const perf = teamPerformance(teams, scoped, events).filter((r) => r.yellow + r.red > 0);
  const carded = players
    .map((p) => ({ p, s: statsOf(stats, p.id) }))
    .filter(({ s }) => s.yellow + s.red > 0)
    .sort((a, b) => b.s.red - a.s.red || b.s.yellow - a.s.yellow);
  const inScope = (tournamentId: string) =>
    (scope.tournamentId === "todos" || scope.tournamentId === tournamentId) &&
    (scope.seasonId === "todas" ||
      tournaments.find((t) => t.id === tournamentId)?.seasonId === scope.seasonId);
  const records = [...autoSanctions(scoped, events), ...manualRecords(sanctions)]
    .filter((s) => inScope(s.tournamentId) && visibleIds.has(s.tournamentId))
    .sort((a, b) => b.date.localeCompare(a.date));
  const pendingSanctions = records.filter((s) => !sanctionProgress(s, matches, players).completed);
  const pendingFines = visibleFines.filter((f) => f.status === "pendiente");
  const yellow = carded.reduce((n, x) => n + x.s.yellow, 0);
  const red = carded.reduce((n, x) => n + x.s.red, 0);

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Competición"
        title="Disciplina"
        description={`Tarjetas de partidos finalizados. Roja = 1 partido; cada ${YELLOW_LIMIT} amarillas en un torneo = 1 partido.`}
        actions={
          manage && (
            <>
              <Button
                variant="outline"
                className="rounded-xl border-border bg-card/60"
                onClick={() => setSanctionOpen(true)}
              >
                <Gavel /> Registrar sanción
              </Button>
              <Button
                onClick={() => setFineOpen(true)}
                className="rounded-xl font-bold shadow-glow"
              >
                <Plus /> Registrar multa
              </Button>
            </>
          )
        }
      />
      <ScopeFilter value={scope} onChange={setScope} />

      <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
        <StatCard label="Amarillas" value={yellow} icon={Square} />
        <StatCard label="Rojas" value={red} icon={Square} tone="secondary" />
        <StatCard
          label="Sanciones por cumplir"
          value={pendingSanctions.length}
          delta={`${records.length} en total`}
          icon={Ban}
        />
        {showFines && (
          <StatCard
            label="Multas pendientes"
            value={pendingFines.length}
            delta={formatCLP(pendingFines.reduce((n, f) => n + f.amount, 0))}
            icon={Receipt}
            tone="secondary"
          />
        )}
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <Panel title="Tarjetas por jugador" className="min-w-0 lg:col-span-2">
          {carded.length === 0 ? (
            <p className="py-10 text-center text-sm text-muted-foreground">
              No hay tarjetas en este alcance.
            </p>
          ) : (
            <div className="max-h-[28rem] overflow-auto">
              <table className="w-full text-sm">
                <thead className="text-left text-xs uppercase tracking-wider text-muted-foreground">
                  <tr className="border-b border-border">
                    <th className="p-3">Jugador</th>
                    <th className="hidden p-3 sm:table-cell">Equipo</th>
                    <th className={th}>TA</th>
                    <th className={th}>TR</th>
                    <th className={th}>PJ</th>
                  </tr>
                </thead>
                <tbody>
                  {carded.map(({ p, s }) => (
                    <tr
                      key={p.id}
                      className="border-b border-border last:border-0 hover:bg-surface/40"
                    >
                      <td className="p-3">
                        <Link
                          to="/jugadores/$playerId"
                          params={{ playerId: p.id }}
                          className="font-semibold hover:underline"
                        >
                          {p.firstName} {p.lastName}
                        </Link>
                      </td>
                      <td className="hidden p-3 text-muted-foreground sm:table-cell">
                        {getTeam(p.teamId)?.name ?? "—"}
                      </td>
                      <td className={`${th} font-display text-base font-bold text-warning`}>
                        {s.yellow}
                      </td>
                      <td className={`${th} font-display text-base font-bold text-destructive`}>
                        {s.red}
                      </td>
                      <td className={th}>{s.matches}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Panel>
        <Panel title="Tarjetas por equipo">
          {perf.length === 0 ? (
            <p className="py-10 text-center text-sm text-muted-foreground">Sin tarjetas.</p>
          ) : (
            <div className="space-y-2">
              {[...perf]
                .sort((a, b) => b.red - a.red || b.yellow - a.yellow)
                .map((r) => {
                  const t = getTeam(r.teamId);
                  return (
                    <div
                      key={r.teamId}
                      className="flex items-center gap-3 rounded-xl bg-surface/50 p-3"
                    >
                      {t && <TeamCrest team={t} size="sm" />}
                      <span className="min-w-0 flex-1 truncate text-sm font-semibold">
                        {t?.name ?? "—"}
                      </span>
                      <span className="font-display text-base font-bold text-warning">
                        {r.yellow}
                      </span>
                      <span className="font-display text-base font-bold text-destructive">
                        {r.red}
                      </span>
                    </div>
                  );
                })}
            </div>
          )}
        </Panel>
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-2">
        <Panel title={`Sanciones (${records.length})`} className="min-w-0">
          <SanctionList records={records} empty="No hay sanciones en este alcance." />
        </Panel>
        {showFines && (
          <Panel title={`Multas (${visibleFines.length})`} className="min-w-0">
            <FineList
              fines={[...visibleFines].sort((a, b) => b.date.localeCompare(a.date))}
              empty="No hay multas registradas."
            />
          </Panel>
        )}
      </div>

      <SanctionFormDialog open={sanctionOpen} onOpenChange={setSanctionOpen} />
      <FineFormDialog open={fineOpen} onOpenChange={setFineOpen} />
    </div>
  );
}
