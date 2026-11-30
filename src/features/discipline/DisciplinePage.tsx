import { useState } from "react";
import { Link } from "@tanstack/react-router";
import { Ban, Gavel, Plus, Receipt, Square } from "lucide-react";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/common/PageHeader";
import { Panel } from "@/components/common/Panel";
import { StatCard } from "@/components/common/StatCard";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import { statsOf, type StatsScope } from "@/features/league/selectors";
import { formatCLP, sanctionProgress, YELLOW_LIMIT } from "@/features/league/discipline-rules";
import {
  isBusy,
  useSanctionRecords,
  useStatsData,
  useVisibleFines,
} from "@/features/league/server-data";
import { useAuth } from "@/features/auth/auth-state";
import { ServerNotice } from "@/components/common/ServerNotice";
import { ScopeFilter } from "@/features/stats/ScopeFilter";
import { SanctionList, FineList } from "./DisciplineLists";
import { SanctionFormDialog } from "./SanctionFormDialog";
import { FineFormDialog } from "./FineFormDialog";
import { useCan } from "@/features/auth/useCan";

const th = "p-3 text-center";

/** Módulo Disciplina: tarjetas (desde eventos), sanciones automáticas/manuales y multas. */
export function DisciplinePage() {
  const { teams, players, matches, getTeam } = useLeague();
  const [scope, setScope] = useState<StatsScope>({ tournamentId: "todos", seasonId: "todas" });
  const [sanctionOpen, setSanctionOpen] = useState(false);
  const [fineOpen, setFineOpen] = useState(false);
  const canDo = useCan();
  // Registrar sanciones y multas contra el backend llega en un bloque posterior.
  const demo = useAuth().mode === "demo";
  const manage = canDo("discipline.manage") && demo;
  // Multas: información privada; cada usuario ve solo las que su rol permite (delegado: su equipo).
  const fineData = useVisibleFines();
  const visibleFines = fineData.fines;
  const showFines =
    canDo("discipline.manage") ||
    visibleFines.length > 0 ||
    teams.some((t) => canDo("fines.view", { teamId: t.id }));

  const statsData = useStatsData(scope);
  const sanctionData = useSanctionRecords(scope);
  const stats = statsData.players;
  const perf = statsData.teams.filter((r) => r.yellow + r.red > 0);
  const carded = players
    .map((p) => ({ p, s: statsOf(stats, p.id) }))
    .filter(({ s }) => s.yellow + s.red > 0)
    .sort((a, b) => b.s.red - a.s.red || b.s.yellow - a.s.yellow);
  const records = sanctionData.records;
  const pendingSanctions = records.filter(
    (s) => !(s.progress ?? sanctionProgress(s, matches, players)).completed,
  );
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
        <StatCard label="Amarillas" value={isBusy(statsData) ? "—" : yellow} icon={Square} />
        <StatCard
          label="Rojas"
          value={isBusy(statsData) ? "—" : red}
          icon={Square}
          tone="secondary"
        />
        <StatCard
          label="Sanciones por cumplir"
          value={isBusy(sanctionData) ? "—" : pendingSanctions.length}
          {...(isBusy(sanctionData) ? {} : { delta: `${records.length} en total` })}
          icon={Ban}
        />
        {showFines && (
          <StatCard
            label="Multas pendientes"
            value={isBusy(fineData) ? "—" : pendingFines.length}
            {...(isBusy(fineData)
              ? {}
              : { delta: formatCLP(pendingFines.reduce((n, f) => n + f.amount, 0)) })}
            icon={Receipt}
            tone="secondary"
          />
        )}
      </div>

      <div className="mt-6 grid gap-6 lg:grid-cols-3">
        <Panel title="Tarjetas por jugador" className="min-w-0 lg:col-span-2">
          {isBusy(statsData) ? (
            <ServerNotice state={statsData} />
          ) : carded.length === 0 ? (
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
          {isBusy(statsData) ? (
            <ServerNotice state={statsData} />
          ) : perf.length === 0 ? (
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
          {sanctionData.error || sanctionData.loading ? (
            <ServerNotice state={sanctionData} />
          ) : (
            <SanctionList records={records} empty="No hay sanciones en este alcance." />
          )}
        </Panel>
        {showFines && (
          <Panel title={`Multas (${visibleFines.length})`} className="min-w-0">
            {fineData.error || fineData.loading ? (
              <ServerNotice state={fineData} />
            ) : (
              <FineList
                fines={[...visibleFines].sort((a, b) => b.date.localeCompare(a.date))}
                empty="No hay multas registradas."
              />
            )}
          </Panel>
        )}
      </div>

      <SanctionFormDialog open={sanctionOpen} onOpenChange={setSanctionOpen} />
      <FineFormDialog open={fineOpen} onOpenChange={setFineOpen} />
    </div>
  );
}
