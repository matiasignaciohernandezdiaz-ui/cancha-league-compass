import { createFileRoute } from "@tanstack/react-router";
import { UserCog } from "lucide-react";
import { PageHeader } from "@/components/common/PageHeader";
import { ModulePlaceholder } from "@/components/common/ModulePlaceholder";

export const Route = createFileRoute("/usuarios")({
  head: () => ({
    meta: [
      { title: "Usuarios · CANCHAPRO AI" },
      { name: "description", content: "Cuentas, roles y permisos." },
      { property: "og:title", content: "Usuarios · CANCHAPRO AI" },
      { property: "og:description", content: "Cuentas, roles y permisos." },
    ],
  }),
  component: Page,
});

function Page() {
  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="CANCHAPRO AI"
        title="Usuarios"
        description="Cuentas, roles y permisos."
      />
      <ModulePlaceholder
        icon={UserCog}
        items={["Administración de usuarios", "Roles y permisos", "Perfil de usuario"]}
      />
    </div>
  );
}
