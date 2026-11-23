import { createFileRoute } from "@tanstack/react-router";
import { PlayerProfile } from "@/features/players/components/PlayerProfile";

export const Route = createFileRoute("/jugadores/$playerId")({
  head: () => ({
    meta: [
      { title: "Perfil del jugador · CANCHAPRO AI" },
      { name: "description", content: "Datos, equipo y estadísticas del jugador." },
      { property: "og:title", content: "Perfil del jugador · CANCHAPRO AI" },
      { property: "og:description", content: "Datos, equipo y estadísticas del jugador." },
    ],
  }),
  component: Page,
});

function Page() {
  const { playerId } = Route.useParams();
  return <PlayerProfile playerId={playerId} />;
}
