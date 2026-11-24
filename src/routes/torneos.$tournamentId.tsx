import { createFileRoute } from "@tanstack/react-router";
import { TournamentProfile } from "@/features/tournaments/components/TournamentProfile";

export const Route = createFileRoute("/torneos/$tournamentId")({
  head: () => ({
    meta: [
      { title: "Torneo · CANCHAPRO AI" },
      {
        name: "description",
        content: "Equipos, partidos, clasificación y estadísticas del torneo.",
      },
      { property: "og:title", content: "Torneo · CANCHAPRO AI" },
      {
        property: "og:description",
        content: "Equipos, partidos, clasificación y estadísticas del torneo.",
      },
    ],
  }),
  component: Page,
});

function Page() {
  const { tournamentId } = Route.useParams();
  return <TournamentProfile tournamentId={tournamentId} />;
}
