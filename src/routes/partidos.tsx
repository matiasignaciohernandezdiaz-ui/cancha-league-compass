import { createFileRoute } from "@tanstack/react-router";
import { CalendarDays } from "lucide-react";
import { PageHeader } from "@/components/common/PageHeader";
import { ModulePlaceholder } from "@/components/common/ModulePlaceholder";

export const Route = createFileRoute("/partidos")({
  head: () => ({
    meta: [
      { title: "Partidos · CANCHAPRO AI" },
      { name: "description", content: "Calendario de encuentros y marcadores." },
      { property: "og:title", content: "Partidos · CANCHAPRO AI" },
      { property: "og:description", content: "Calendario de encuentros y marcadores." },
    ],
  }),
  component: Page,
});

function Page() {
  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="CANCHAPRO AI"
        title="Partidos"
        description="Calendario de encuentros y marcadores."
      />
      <ModulePlaceholder
        icon={CalendarDays}
        items={["Calendario", "Fecha y horario", "Marcadores", "Estado del partido"]}
      />
    </div>
  );
}
