import { createFileRoute, Outlet } from "@tanstack/react-router";
export const Route = createFileRoute("/partidos")({ component: () => <Outlet /> });
