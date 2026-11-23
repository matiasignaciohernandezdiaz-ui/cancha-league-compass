import { createFileRoute } from "@tanstack/react-router";
import { Trophy } from "lucide-react";
import { PageHeader } from "@/components/common/PageHeader";
import { ModulePlaceholder } from "@/components/common/ModulePlaceholder";

export const Route = createFileRoute("/torneos")({
  head: () => ({
    meta: [
      { title: "Torneos · CANCHAPRO AI" },
      { name: "description", content: "Crea y administra las competiciones." },
      { property: "og:title", content: "Torneos · CANCHAPRO AI" },
      { property: "og:description", content: "Crea y administra las competiciones." },
    ],
  }),
  component: Page,
});

function Page() {
  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="CANCHAPRO AI"
        title="Torneos"
        description="Crea y administra las competiciones."
      />
      <ModulePlaceholder
        icon={Trophy}
        items={[
          "Crear torneo",
          "Equipos participantes",
          "Fechas de inicio y fin",
          "Estado del torneo",
        ]}
      />
    </div>
  );
}
