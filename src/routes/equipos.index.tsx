import { createFileRoute } from "@tanstack/react-router";
import { TeamsList } from "@/features/teams/components/TeamsList";

export const Route = createFileRoute("/equipos/")({
  head: () => ({
    meta: [
      { title: "Equipos · CANCHAPRO AI" },
      { name: "description", content: "Registra, edita y administra los equipos de tu liga." },
      { property: "og:title", content: "Equipos · CANCHAPRO AI" },
      {
        property: "og:description",
        content: "Registra, edita y administra los equipos de tu liga.",
      },
    ],
  }),
  component: TeamsList,
});
