import { createFileRoute } from "@tanstack/react-router";
import { LoginPage } from "@/features/users/LoginPage";

export const Route = createFileRoute("/ingresar")({
  head: () => ({
    meta: [
      { title: "Ingresar · CANCHAPRO AI" },
      { name: "description", content: "Ingreso de demostración." },
      { property: "og:title", content: "Ingresar · CANCHAPRO AI" },
      { property: "og:description", content: "Ingreso de demostración." },
    ],
  }),
  component: LoginPage,
});
