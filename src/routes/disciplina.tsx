import { createFileRoute } from "@tanstack/react-router";
import { DisciplinePage } from "@/features/discipline/DisciplinePage";

export const Route = createFileRoute("/disciplina")({
  head: () => ({
    meta: [
      { title: "Disciplina · CANCHAPRO AI" },
      { name: "description", content: "Tarjetas, sanciones y multas." },
      { property: "og:title", content: "Disciplina · CANCHAPRO AI" },
      { property: "og:description", content: "Tarjetas, sanciones y multas." },
    ],
  }),
  component: DisciplinePage,
});
