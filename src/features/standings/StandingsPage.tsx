import { useState } from "react";
import { Link } from "@tanstack/react-router";
import { ListOrdered } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { PageHeader } from "@/components/common/PageHeader";
import { Panel } from "@/components/common/Panel";
import { useLeague } from "@/features/league/store";
import { mainTournament } from "@/features/league/selectors";
import { formatLabel, tournamentStatus } from "@/features/league/labels";
import { TournamentStandings } from "./TournamentStandings";
import { useVisibleTournaments } from "@/features/auth/useCan";

/** Módulo Clasificación: tabla del torneo elegido, calculada solo con partidos finalizados. */
export function StandingsPage() {
  const { currentUser } = useLeague();
  const tournaments = useVisibleTournaments();
  const pref = currentUser?.preferences.defaultTournamentId;
  const [selected, setSelected] = useState<string | undefined>(() =>
    pref && tournaments.some((t) => t.id === pref)
      ? pref
      : (mainTournament(tournaments)?.id ?? tournaments[0]?.id),
  );
  const t = tournaments.find((x) => x.id === selected) ?? tournaments[0];

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Competición"
        title="Clasificación"
        description="Tabla de posiciones calculada con los partidos finalizados. Victoria 3, empate 1."
      />
      {!t ? (
        <div className="pitch-lines flex flex-col items-center rounded-2xl border border-dashed border-border bg-card py-16 text-center">
          <ListOrdered className="h-12 w-12 text-muted-foreground" />
          <h2 className="mt-4 text-2xl font-bold uppercase">Aún no hay torneos</h2>
          <p className="mt-1 text-sm text-muted-foreground">Crea un torneo para ver su tabla.</p>
          <Button asChild className="mt-5 font-bold">
            <Link to="/torneos">Ir a torneos</Link>
          </Button>
        </div>
      ) : (
        <>
          <div className="mb-5 flex flex-col gap-3 rounded-2xl border border-border bg-card p-3 sm:flex-row sm:items-center">
            <Select value={t.id} onValueChange={setSelected}>
              <SelectTrigger className="w-full sm:w-72" aria-label="Elegir torneo">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {tournaments.map((x) => (
                  <SelectItem key={x.id} value={x.id}>
                    {x.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            <p className="text-sm text-muted-foreground">
              {formatLabel[t.format]} · {tournamentStatus[t.status].label}
            </p>
          </div>
          <Panel
            title={t.name}
            action={
              <Link
                to="/torneos/$tournamentId"
                params={{ tournamentId: t.id }}
                className="text-xs font-semibold text-primary hover:underline"
              >
                Ver torneo
              </Link>
            }
          >
            <TournamentStandings tournament={t} />
          </Panel>
        </>
      )}
    </div>
  );
}
