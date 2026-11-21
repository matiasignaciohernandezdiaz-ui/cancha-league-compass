import { createFileRoute } from "@tanstack/react-router";
import { Shield } from "lucide-react";
import { PageHeader } from "@/components/common/PageHeader";
import { ModulePlaceholder } from "@/components/common/ModulePlaceholder";

export const Route = createFileRoute("/equipos")({
  head: () => ({
    meta: [
      { title: "Equipos · CANCHAPRO AI" },
      { name: "description", content: "Gestiona los clubes inscritos en la liga." },
      { property: "og:title", content: "Equipos · CANCHAPRO AI" },
      { property: "og:description", content: "Gestiona los clubes inscritos en la liga." },
    ],
  }),
  component: Page,
});

function Page() {
  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader eyebrow="CANCHAPRO AI" title="Equipos" description="Gestiona los clubes inscritos en la liga." />
      <ModulePlaceholder icon={Shield} items={['Listado de equipos', 'Escudos', 'Entrenador', 'Cantidad de jugadores', 'Ver, editar y registrar']} />
    </div>
  );
}
