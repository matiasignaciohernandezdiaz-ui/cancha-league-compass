import { createFileRoute } from "@tanstack/react-router";
import { Users } from "lucide-react";
import { PageHeader } from "@/components/common/PageHeader";
import { ModulePlaceholder } from "@/components/common/ModulePlaceholder";

export const Route = createFileRoute("/jugadores")({
  head: () => ({
    meta: [
      { title: "Jugadores · CANCHAPRO AI" },
      { name: "description", content: "Plantillas, perfiles y rendimiento individual." },
      { property: "og:title", content: "Jugadores · CANCHAPRO AI" },
      { property: "og:description", content: "Plantillas, perfiles y rendimiento individual." },
    ],
  }),
  component: Page,
});

function Page() {
  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="CANCHAPRO AI"
        title="Jugadores"
        description="Plantillas, perfiles y rendimiento individual."
      />
      <ModulePlaceholder
        icon={Users}
        items={[
          "Fotografía o avatar",
          "Equipo y posición",
          "Número de camiseta",
          "Estadísticas básicas",
          "Perfil individual",
        ]}
      />
    </div>
  );
}
