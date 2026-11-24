import { createFileRoute } from "@tanstack/react-router";
import { MatchCenter } from "@/features/matches/components/MatchCenter";

export const Route = createFileRoute("/partidos/$matchId")({
  head: () => ({
    meta: [
      { title: "Partido · CANCHAPRO AI" },
      { name: "description", content: "Marcador, eventos y convocatorias del partido." },
      { property: "og:title", content: "Partido · CANCHAPRO AI" },
      { property: "og:description", content: "Marcador, eventos y convocatorias del partido." },
    ],
  }),
  component: Page,
});

function Page() {
  const { matchId } = Route.useParams();
  return <MatchCenter matchId={matchId} />;
}
