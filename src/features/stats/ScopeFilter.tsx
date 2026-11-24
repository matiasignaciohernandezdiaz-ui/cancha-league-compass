import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useLeague } from "@/features/league/store";
import type { StatsScope } from "@/features/league/selectors";
import { useVisibleTournaments } from "@/features/auth/useCan";

/** Filtro de alcance (torneo y temporada) con la barra de filtros estándar. */
export function ScopeFilter({
  value,
  onChange,
}: {
  value: StatsScope;
  onChange: (s: StatsScope) => void;
}) {
  const { seasons } = useLeague();
  const tournaments = useVisibleTournaments();
  return (
    <div className="mb-5 grid grid-cols-1 gap-2 rounded-2xl border border-border bg-card p-3 sm:grid-cols-2 xl:flex">
      <Select
        value={value.tournamentId}
        onValueChange={(v) => onChange({ ...value, tournamentId: v })}
      >
        <SelectTrigger className="w-full xl:w-64" aria-label="Filtrar por torneo">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="todos">Todos los torneos</SelectItem>
          {tournaments.map((t) => (
            <SelectItem key={t.id} value={t.id}>
              {t.name}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
      <Select value={value.seasonId} onValueChange={(v) => onChange({ ...value, seasonId: v })}>
        <SelectTrigger className="w-full xl:w-56" aria-label="Filtrar por temporada">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="todas">Todas las temporadas</SelectItem>
          {seasons.map((s) => (
            <SelectItem key={s.id} value={s.id}>
              {s.name}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </div>
  );
}
