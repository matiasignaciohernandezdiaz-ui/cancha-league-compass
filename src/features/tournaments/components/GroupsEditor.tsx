import { useEffect, useState } from "react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { TeamCrest } from "@/components/common/TeamCrest";
import { useLeague } from "@/features/league/store";
import { useActions } from "@/features/league/actions";
import { autoGroups } from "@/features/league/fixtures";
import { groupName } from "@/features/league/match-rules";
import type { Tournament } from "@/features/league/types";

const toAssignment = (groups: string[][]) =>
  Object.fromEntries(groups.flatMap((g, i) => g.map((id) => [id, String(i)])));

/** Asignación de equipos a grupos (antes de generar la fase de grupos). */
export function GroupsEditor({ tournament: t }: { tournament: Tournament }) {
  const { getTeam } = useLeague();
  const { setGroups } = useActions();
  const count = t.groupCount ?? 2;
  const initial = () => toAssignment(t.groups ?? autoGroups(t.teamIds, count));
  const [assign, setAssign] = useState<Record<string, string>>(initial);
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => setAssign(initial()), [t.groups, t.teamIds.join(), count]);

  const save = async () => {
    const groups = Array.from({ length: count }, (_, g) =>
      t.teamIds.filter((id) => assign[id] === String(g)),
    );
    const res = await setGroups(t.id, groups);
    if (res.ok) toast.success("Grupos guardados", { description: t.name });
    else toast.error("Grupos no válidos", { description: res.error });
  };

  if (t.teamIds.length === 0)
    return (
      <p className="py-6 text-center text-sm text-muted-foreground">
        Inscribe equipos para armar los grupos.
      </p>
    );

  return (
    <div>
      <p className="mb-3 text-xs text-muted-foreground">
        {t.groups
          ? "Grupos guardados. Puedes ajustarlos hasta generar la fase de grupos."
          : "Propuesta automática según el orden de inscripción. Ajústala y guárdala."}
      </p>
      <div className="grid gap-2 sm:grid-cols-2">
        {t.teamIds.map((id) => {
          const team = getTeam(id);
          return (
            <div key={id} className="flex items-center gap-3 rounded-xl bg-surface/50 p-3">
              {team && <TeamCrest team={team} size="sm" />}
              <span className="min-w-0 flex-1 truncate text-sm font-semibold">
                {team?.name ?? "—"}
              </span>
              <Select
                value={assign[id] ?? ""}
                onValueChange={(v) => setAssign((a) => ({ ...a, [id]: v }))}
              >
                <SelectTrigger className="w-28" aria-label={`Grupo de ${team?.name ?? ""}`}>
                  <SelectValue placeholder="Grupo" />
                </SelectTrigger>
                <SelectContent>
                  {Array.from({ length: count }, (_, g) => (
                    <SelectItem key={g} value={String(g)}>
                      {groupName(g)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
          );
        })}
      </div>
      <div className="mt-3 flex flex-wrap justify-end gap-2">
        <Button
          size="sm"
          variant="outline"
          className="border-border"
          onClick={() => setAssign(toAssignment(autoGroups(t.teamIds, count)))}
        >
          Repartir automáticamente
        </Button>
        <Button size="sm" className="font-bold" onClick={save}>
          Guardar grupos
        </Button>
      </div>
    </div>
  );
}
