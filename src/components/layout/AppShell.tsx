import type { ReactNode } from "react";
import { SidebarInset, SidebarProvider } from "@/components/ui/sidebar";
import { AppSidebar } from "./AppSidebar";
import { Topbar } from "./Topbar";
import { Toaster } from "@/components/ui/sonner";
import { TeamsProvider } from "@/features/teams/store";
import { LeagueProvider } from "@/features/league/store";

export function AppShell({ children }: { children: ReactNode }) {
  return (
    <TeamsProvider>
      <LeagueProvider>
        <SidebarProvider>
          <div className="flex min-h-screen w-full">
            <AppSidebar />
            <SidebarInset className="bg-background">
              <Topbar />
              <main className="flex-1 px-4 py-6 md:px-8 md:py-8">{children}</main>
            </SidebarInset>
          </div>
        </SidebarProvider>
        <Toaster richColors position="top-right" />
      </LeagueProvider>
    </TeamsProvider>
  );
}
