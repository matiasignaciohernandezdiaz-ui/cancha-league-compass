import { createFileRoute } from "@tanstack/react-router";
import { TournamentsList } from "@/features/tournaments/components/TournamentsList";

export const Route = createFileRoute("/torneos/")({
  head: () => ({
    meta: [
      { title: "Torneos · CANCHAPRO AI" },
      { name: "description", content: "Crea y administra las competiciones." },
      { property: "og:title", content: "Torneos · CANCHAPRO AI" },
      { property: "og:description", content: "Crea y administra las competiciones." },
    ],
  }),
  component: TournamentsList,
});
