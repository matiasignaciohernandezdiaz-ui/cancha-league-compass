import { createFileRoute } from "@tanstack/react-router";
import { ProfilePage } from "@/features/users/ProfilePage";

export const Route = createFileRoute("/perfil")({
  head: () => ({
    meta: [
      { title: "Perfil · CANCHAPRO AI" },
      { name: "description", content: "Perfil y preferencias del usuario." },
      { property: "og:title", content: "Perfil · CANCHAPRO AI" },
      { property: "og:description", content: "Perfil y preferencias del usuario." },
    ],
  }),
  component: ProfilePage,
});
