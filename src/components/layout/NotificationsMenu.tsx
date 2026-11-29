import { useNavigate } from "@tanstack/react-router";
import { Bell } from "lucide-react";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { ServerNotice } from "@/components/common/ServerNotice";
import { useNotifications, type NotificationItem } from "@/features/league/server-data";

/** Campana de la barra superior: notificaciones según el rol (en modo api, las del servidor). */
export function NotificationsMenu() {
  const notifications = useNotifications();
  const { items, markRead } = notifications;
  const navigate = useNavigate();
  const unread = items.filter((n) => !n.read);

  const open = (n: NotificationItem) => {
    if (!n.read) markRead([n.id]);
    if (n.matchId) navigate({ to: "/partidos/$matchId", params: { matchId: n.matchId } });
    else navigate({ to: "/disciplina" });
  };

  return (
    <DropdownMenu>
      <DropdownMenuTrigger
        className="relative grid h-10 w-10 place-items-center rounded-xl bg-card text-muted-foreground hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
        aria-label={`Notificaciones${unread.length ? ` (${unread.length} sin leer)` : ""}`}
      >
        <Bell className="h-[18px] w-[18px]" />
        {unread.length > 0 && (
          <span className="absolute -right-1 -top-1 grid h-5 min-w-5 place-items-center rounded-full bg-primary px-1 text-[10px] font-bold text-primary-foreground">
            {unread.length > 99 ? "99+" : unread.length}
          </span>
        )}
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="w-80 max-w-[calc(100vw-2rem)]">
        <div className="flex items-center justify-between gap-2 pr-2">
          <DropdownMenuLabel>Notificaciones</DropdownMenuLabel>
          {unread.length > 0 && (
            <button
              type="button"
              className="text-xs font-semibold text-primary hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
              onClick={() => markRead(unread.map((n) => n.id))}
            >
              Marcar todas como leídas
            </button>
          )}
        </div>
        <DropdownMenuSeparator />
        {notifications.error || notifications.loading ? (
          <ServerNotice state={notifications} />
        ) : items.length === 0 ? (
          <p className="px-3 py-6 text-center text-sm text-muted-foreground">
            No hay notificaciones.
          </p>
        ) : (
          <div className="max-h-96 overflow-y-auto">
            {items.map((n) => {
              const isUnread = !n.read;
              return (
                <DropdownMenuItem
                  key={n.id}
                  onSelect={() => open(n)}
                  className="flex items-start gap-2.5 py-2"
                >
                  <span
                    className={`mt-1.5 h-2 w-2 shrink-0 rounded-full ${isUnread ? "bg-primary" : "bg-transparent"}`}
                    aria-hidden
                  />
                  <span className="min-w-0">
                    <span
                      className={`block text-sm ${isUnread ? "font-semibold" : "text-muted-foreground"}`}
                    >
                      {n.title}
                    </span>
                    <span className="block text-xs text-muted-foreground">{n.description}</span>
                  </span>
                </DropdownMenuItem>
              );
            })}
          </div>
        )}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
