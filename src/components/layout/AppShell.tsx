import type { ReactNode } from "react";
import { SidebarInset, SidebarProvider } from "@/components/ui/sidebar";
import { AppSidebar } from "./AppSidebar";
import { Topbar } from "./Topbar";
import { Toaster } from "@/components/ui/sonner";
import { LeagueProvider } from "@/features/league/store";

export function AppShell({ children }: { children: ReactNode }) {
  return (
    <LeagueProvider>
      <SidebarProvider>
        {/* Accesibilidad: saltar la navegación con el teclado (visible solo al recibir foco). */}
        <a
          href="#contenido"
          className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-4 focus:z-50 focus:rounded-xl focus:bg-primary focus:px-4 focus:py-2 focus:text-sm focus:font-bold focus:text-primary-foreground"
        >
          Saltar al contenido
        </a>
        <div className="flex min-h-screen w-full">
          <AppSidebar />
          <SidebarInset className="min-w-0 bg-background">
            <Topbar />
            {/* SidebarInset ya es el <main> de la página: aquí un div evita landmarks anidados. */}
            <div
              id="contenido"
              tabIndex={-1}
              className="flex-1 px-4 py-6 outline-none md:px-8 md:py-8"
            >
              {children}
            </div>
          </SidebarInset>
        </div>
      </SidebarProvider>
      <Toaster richColors position="top-right" />
    </LeagueProvider>
  );
}
