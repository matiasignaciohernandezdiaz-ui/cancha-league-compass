import { Link, useRouterState } from "@tanstack/react-router";
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  useSidebar,
} from "@/components/ui/sidebar";
import { useLeague } from "@/features/league/store";
import { currentRound, mainTournament, totalRounds } from "@/features/league/selectors";
import { useCan } from "@/features/auth/useCan";
import { useAuth } from "@/features/auth/auth-state";
import { navGroups } from "./nav-items";
import { Logo } from "./Logo";

export function AppSidebar() {
  const { state, setOpenMobile } = useSidebar();
  const { tournaments, matches } = useLeague();
  const main = mainTournament(tournaments);
  const round = main ? currentRound(main, matches) : undefined;
  const canDo = useCan();
  const demo = useAuth().mode === "demo";
  const collapsed = state === "collapsed";
  const path = useRouterState({ select: (r) => r.location.pathname });

  return (
    <Sidebar collapsible="icon" className="border-sidebar-border">
      <SidebarHeader className="px-3 py-4">
        <Logo compact={collapsed} />
      </SidebarHeader>
      <SidebarContent>
        {navGroups
          .map((g) => ({
            ...g,
            items: g.items.filter(
              (i) => (demo || !i.demoOnly) && (!i.permission || canDo(i.permission)),
            ),
          }))
          .filter((g) => g.items.length > 0)
          .map((g) => (
            <SidebarGroup key={g.label}>
              <SidebarGroupLabel className="text-[11px] uppercase tracking-[0.16em] text-muted-foreground/70">
                {g.label}
              </SidebarGroupLabel>
              <SidebarGroupContent>
                <SidebarMenu>
                  {g.items.map((item) => {
                    const active = item.to === "/" ? path === "/" : path.startsWith(item.to);
                    return (
                      <SidebarMenuItem key={item.to}>
                        <SidebarMenuButton
                          asChild
                          isActive={active}
                          tooltip={item.title}
                          className="h-10 data-[active=true]:bg-primary/12 data-[active=true]:text-primary data-[active=true]:font-semibold"
                        >
                          <Link to={item.to} onClick={() => setOpenMobile(false)}>
                            <item.icon className="h-[18px] w-[18px]" />
                            <span>{item.title}</span>
                          </Link>
                        </SidebarMenuButton>
                      </SidebarMenuItem>
                    );
                  })}
                </SidebarMenu>
              </SidebarGroupContent>
            </SidebarGroup>
          ))}
      </SidebarContent>
      <SidebarFooter className="p-3">
        {!collapsed && main && (
          <div className="rounded-xl bg-hero border border-border p-3">
            <p className="text-xs text-muted-foreground">Temporada</p>
            <p className="font-display text-lg font-bold">{main.name}</p>
            {round !== undefined && (
              <p className="text-xs text-primary">
                Fecha {round} de {totalRounds(main, matches)}
              </p>
            )}
          </div>
        )}
      </SidebarFooter>
    </Sidebar>
  );
}
