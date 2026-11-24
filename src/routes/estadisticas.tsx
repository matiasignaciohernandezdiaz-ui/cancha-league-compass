import { createFileRoute } from "@tanstack/react-router";
import { StatsPage } from "@/features/stats/StatsPage";

export const Route = createFileRoute("/estadisticas")({
  head: () => ({
    meta: [
      { title: "Estadísticas · CANCHAPRO AI" },
      { name: "description", content: "Rendimiento de equipos y jugadores." },
      { property: "og:title", content: "Estadísticas · CANCHAPRO AI" },
      { property: "og:description", content: "Rendimiento de equipos y jugadores." },
    ],
  }),
  component: StatsPage,
});
