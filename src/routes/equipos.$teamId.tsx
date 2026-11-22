import { createFileRoute } from "@tanstack/react-router";
import { TeamProfile } from "@/features/teams/components/TeamProfile";

export const Route = createFileRoute("/equipos/$teamId")({
  head: () => ({
    meta: [
      { title: "Perfil del equipo · CANCHAPRO AI" },
      { name: "description", content: "Plantilla, estadísticas e información del equipo." },
      { property: "og:title", content: "Perfil del equipo · CANCHAPRO AI" },
      { property: "og:description", content: "Plantilla, estadísticas e información del equipo." },
    ],
  }),
  component: Page,
});

function Page() {
  const { teamId } = Route.useParams();
  return <TeamProfile teamId={teamId} />;
}
