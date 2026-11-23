import { createFileRoute } from "@tanstack/react-router";
import { PlayersList } from "@/features/players/components/PlayersList";

export const Route = createFileRoute("/jugadores/")({
  head: () => ({
    meta: [
      { title: "Jugadores · CANCHAPRO AI" },
      { name: "description", content: "Plantillas, perfiles y rendimiento individual." },
      { property: "og:title", content: "Jugadores · CANCHAPRO AI" },
      { property: "og:description", content: "Plantillas, perfiles y rendimiento individual." },
    ],
  }),
  component: PlayersList,
});
