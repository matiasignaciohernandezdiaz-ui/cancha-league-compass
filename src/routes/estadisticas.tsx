import { createFileRoute } from "@tanstack/react-router";
import { BarChart3 } from "lucide-react";
import { PageHeader } from "@/components/common/PageHeader";
import { ModulePlaceholder } from "@/components/common/ModulePlaceholder";

export const Route = createFileRoute("/estadisticas")({
  head: () => ({
    meta: [
      { title: "Estadísticas · CANCHAPRO AI" },
      { name: "description", content: "Rendimiento de equipos y jugadores." },
      { property: "og:title", content: "Estadísticas · CANCHAPRO AI" },
      { property: "og:description", content: "Rendimiento de equipos y jugadores." },
    ],
  }),
  component: Page,
});

function Page() {
  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="CANCHAPRO AI"
        title="Estadísticas"
        description="Rendimiento de equipos y jugadores."
      />
      <ModulePlaceholder
        icon={BarChart3}
        items={[
          "Rendimiento de equipos",
          "Goleadores",
          "Estadísticas individuales",
          "Gráficos comparativos",
        ]}
      />
    </div>
  );
}
