import { createFileRoute } from "@tanstack/react-router";
import { ListOrdered } from "lucide-react";
import { PageHeader } from "@/components/common/PageHeader";
import { ModulePlaceholder } from "@/components/common/ModulePlaceholder";

export const Route = createFileRoute("/clasificacion")({
  head: () => ({
    meta: [
      { title: "Clasificación · CANCHAPRO AI" },
      { name: "description", content: "Tabla de posiciones actualizada." },
      { property: "og:title", content: "Clasificación · CANCHAPRO AI" },
      { property: "og:description", content: "Tabla de posiciones actualizada." },
    ],
  }),
  component: Page,
});

function Page() {
  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="CANCHAPRO AI"
        title="Clasificación"
        description="Tabla de posiciones actualizada."
      />
      <ModulePlaceholder
        icon={ListOrdered}
        items={["PJ · G · E · P", "Goles a favor y en contra", "Diferencia de goles", "Puntos"]}
      />
    </div>
  );
}
