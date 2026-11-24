import { createFileRoute } from "@tanstack/react-router";
import { UsersPage } from "@/features/users/UsersPage";

export const Route = createFileRoute("/usuarios")({
  head: () => ({
    meta: [
      { title: "Usuarios · CANCHAPRO AI" },
      { name: "description", content: "Cuentas, roles y permisos." },
      { property: "og:title", content: "Usuarios · CANCHAPRO AI" },
      { property: "og:description", content: "Cuentas, roles y permisos." },
    ],
  }),
  component: UsersPage,
});
