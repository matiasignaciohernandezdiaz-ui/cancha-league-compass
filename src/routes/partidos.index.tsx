import { createFileRoute } from "@tanstack/react-router";
import { MatchesList } from "@/features/matches/components/MatchesList";

export const Route = createFileRoute("/partidos/")({
  head: () => ({
    meta: [
      { title: "Partidos · CANCHAPRO AI" },
      { name: "description", content: "Calendario de encuentros y marcadores." },
      { property: "og:title", content: "Partidos · CANCHAPRO AI" },
      { property: "og:description", content: "Calendario de encuentros y marcadores." },
    ],
  }),
  component: MatchesList,
});
