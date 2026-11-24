import { createFileRoute } from "@tanstack/react-router";
import { StandingsPage } from "@/features/standings/StandingsPage";

export const Route = createFileRoute("/clasificacion")({
  head: () => ({
    meta: [
      { title: "Clasificación · CANCHAPRO AI" },
      { name: "description", content: "Tabla de posiciones actualizada." },
      { property: "og:title", content: "Clasificación · CANCHAPRO AI" },
      { property: "og:description", content: "Tabla de posiciones actualizada." },
    ],
  }),
  component: StandingsPage,
});
