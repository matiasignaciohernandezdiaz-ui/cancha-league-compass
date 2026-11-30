import { useEffect, useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Panel } from "@/components/common/Panel";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import { rosterOf } from "@/features/league/selectors";
import { MIN_SQUAD } from "@/features/league/match-rules";
import { PlayerStatusBadge } from "@/features/players/components/PlayerBits";
import type { Match } from "@/features/league/types";
import { useCan } from "@/features/auth/useCan";

/** Convocatoria de un equipo: solo jugadores de su plantilla; los suspendidos no se pueden convocar. */
function SquadColumn({ match, side }: { match: Match; side: "home" | "away" }) {
  const { players, getTeam } = useLeague();
  const { setSquad } = useActions();
  const teamId = side === "home" ? match.homeId : match.awayId;
  const saved = side === "home" ? match.homeSquad : match.awaySquad;
  const team = getTeam(teamId);
  const roster = rosterOf(players, teamId);
  const canDo = useCan();
  const editable =
    match.status !== "finalizado" &&
    match.status !== "cancelado" &&
    canDo("match.squad", { teamId, match });
  const [selected, setSelected] = useState<string[]>(saved);
  useEffect(() => setSelected(saved), [saved]);
  const dirty = selected.length !== saved.length || selected.some((id) => !saved.includes(id));

  const save = async (ids: string[]) => {
    const res = await setSquad(match.id, side, ids);
    if (res.ok)
      toast.success("Convocatoria guardada", {
        description: `${team?.name ?? ""}: ${ids.length} jugadores`,
      });
    else {
      toast.error("No se pudo guardar", { description: res.error });
      setSelected(saved);
    }
  };
  const available = roster.filter((p) => p.status === "activo").map((p) => p.id);

  return (
    <div className="min-w-0">
      <div className="mb-3 flex items-center gap-3">
        {team && <TeamCrest team={team} size="sm" />}
        <p className="flex-1 truncate text-sm font-semibold">{team?.name ?? "—"}</p>
        <span
          className={`text-xs ${saved.length < MIN_SQUAD ? "text-warning" : "text-muted-foreground"}`}
        >
          {saved.length} convocados
        </span>
      </div>
      {roster.length === 0 ? (
        <p className="py-6 text-center text-sm text-muted-foreground">
          Sin jugadores en la plantilla.
        </p>
      ) : (
        <div className="max-h-72 space-y-1 overflow-y-auto rounded-xl border border-border bg-surface/50 p-2">
          {roster.map((p) => {
            const id = `sq-${match.id}-${p.id}`;
            const blocked = p.status === "suspendido" && !saved.includes(p.id);
            return (
              <label
                key={p.id}
                htmlFor={id}
                className={`flex items-center gap-2.5 rounded-lg p-2 ${editable && !blocked ? "cursor-pointer hover:bg-surface" : "opacity-70"}`}
              >
                <Checkbox
                  id={id}
                  aria-label={`Convocar a ${p.firstName} ${p.lastName}, dorsal ${p.number}`}
                  disabled={!editable || blocked}
                  checked={selected.includes(p.id)}
                  onCheckedChange={(c) =>
                    setSelected((s) => (c === true ? [...s, p.id] : s.filter((x) => x !== p.id)))
                  }
                />
                <span className="w-7 font-display text-base font-bold text-primary">
                  {p.number}
                </span>
                <span className="min-w-0 flex-1 truncate text-sm">
                  {p.firstName} {p.lastName}
                </span>
                {p.status !== "activo" && <PlayerStatusBadge status={p.status} />}
              </label>
            );
          })}
        </div>
      )}
      {editable && roster.length > 0 && (
        <div className="mt-3 flex flex-wrap gap-2">
          <Button
            type="button"
            size="sm"
            variant="outline"
            className="border-border"
            onClick={() => setSelected([...new Set([...available, ...saved])])}
          >
            Convocar disponibles
          </Button>
          <Button
            type="button"
            size="sm"
            className="font-bold"
            disabled={!dirty}
            onClick={() => save(selected)}
          >
            Guardar
          </Button>
        </div>
      )}
    </div>
  );
}

export function MatchSquadPanel({ match }: { match: Match }) {
  return (
    <Panel title="Convocatoria">
      <p className="mb-4 text-xs text-muted-foreground">
        Mínimo {MIN_SQUAD} convocados por equipo para iniciar el partido. Solo los convocados pueden
        tener eventos y suman partidos jugados.
      </p>
      <div className="grid gap-6 md:grid-cols-2">
        <SquadColumn match={match} side="home" />
        <SquadColumn match={match} side="away" />
      </div>
    </Panel>
  );
}
