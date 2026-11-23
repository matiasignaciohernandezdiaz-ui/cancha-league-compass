import { createFileRoute } from "@tanstack/react-router";
import { ShieldAlert } from "lucide-react";
import { PageHeader } from "@/components/common/PageHeader";
import { ModulePlaceholder } from "@/components/common/ModulePlaceholder";

export const Route = createFileRoute("/disciplina")({
  head: () => ({
    meta: [
      { title: "Disciplina · CANCHAPRO AI" },
      { name: "description", content: "Tarjetas, sanciones y multas." },
      { property: "og:title", content: "Disciplina · CANCHAPRO AI" },
      { property: "og:description", content: "Tarjetas, sanciones y multas." },
    ],
  }),
  component: Page,
});

function Page() {
  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="CANCHAPRO AI"
        title="Disciplina"
        description="Tarjetas, sanciones y multas."
      />
      <ModulePlaceholder
        icon={ShieldAlert}
        items={[
          "Tarjetas amarillas",
          "Tarjetas rojas",
          "Sanciones",
          "Multas",
          "Historial disciplinario",
        ]}
      />
    </div>
  );
}
