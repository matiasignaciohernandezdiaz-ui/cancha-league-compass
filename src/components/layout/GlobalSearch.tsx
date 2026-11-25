import { useMemo, useRef, useState } from "react";
import { useNavigate } from "@tanstack/react-router";
import { CalendarDays, Search, Shield, Trophy, User } from "lucide-react";
import { Input } from "@/components/ui/input";
import { useLeague } from "@/features/league/store";
import {
  globalSearch,
  MIN_QUERY,
  type SearchKind,
  type SearchResult,
} from "@/features/league/search";

const groupLabel: Record<SearchKind, string> = {
  equipo: "Equipos",
  jugador: "Jugadores",
  partido: "Partidos",
  torneo: "Torneos",
};
const groupIcon = { equipo: Shield, jugador: User, partido: CalendarDays, torneo: Trophy };

/** Buscador de la barra superior: resultados en tiempo real, navegación con teclado y ratón. */
export function GlobalSearch() {
  const { teams, players, matches, tournaments, actor } = useLeague();
  const navigate = useNavigate();
  const [q, setQ] = useState("");
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);
  const box = useRef<HTMLDivElement>(null);
  const results = useMemo(
    () => globalSearch(q, actor, { teams, players, matches, tournaments }),
    [q, actor, teams, players, matches, tournaments],
  );

  const go = (r: SearchResult) => {
    setOpen(false);
    setQ("");
    if (r.kind === "equipo") navigate({ to: "/equipos/$teamId", params: { teamId: r.id } });
    else if (r.kind === "jugador")
      navigate({ to: "/jugadores/$playerId", params: { playerId: r.id } });
    else if (r.kind === "partido")
      navigate({ to: "/partidos/$matchId", params: { matchId: r.id } });
    else navigate({ to: "/torneos/$tournamentId", params: { tournamentId: r.id } });
  };
  const onKey = (e: React.KeyboardEvent) => {
    if (e.key === "Escape") return setOpen(false);
    if (!results.length) return;
    if (e.key === "ArrowDown") {
      e.preventDefault();
      setActive((a) => (a + 1) % results.length);
    } else if (e.key === "ArrowUp") {
      e.preventDefault();
      setActive((a) => (a - 1 + results.length) % results.length);
    } else if (e.key === "Enter") {
      e.preventDefault();
      go(results[active] ?? results[0]!);
    }
  };
  const show = open && q.trim().length >= MIN_QUERY;

  return (
    <div
      ref={box}
      className="relative hidden max-w-sm flex-1 sm:block"
      onBlur={(e) => {
        if (!box.current?.contains(e.relatedTarget as Node | null)) setOpen(false);
      }}
    >
      <Search className="absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
      <Input
        value={q}
        onChange={(e) => {
          setQ(e.target.value);
          setActive(0);
          setOpen(true);
        }}
        onFocus={() => setOpen(true)}
        onKeyDown={onKey}
        placeholder="Buscar equipos, jugadores, partidos…"
        className="h-10 rounded-xl border-border bg-card pl-9"
        role="combobox"
        aria-expanded={show}
        aria-controls="global-search-results"
        aria-label="Búsqueda global"
      />
      {show && (
        <div
          id="global-search-results"
          role="listbox"
          className="absolute left-0 right-0 top-12 z-30 max-h-[70vh] overflow-y-auto rounded-xl border border-border bg-popover p-1 shadow-card"
        >
          {results.length === 0 ? (
            <p className="px-3 py-6 text-center text-sm text-muted-foreground">
              Sin coincidencias para «{q.trim()}».
            </p>
          ) : (
            (Object.keys(groupLabel) as SearchKind[]).map((kind) => {
              const items = results.filter((r) => r.kind === kind);
              if (!items.length) return null;
              const Icon = groupIcon[kind];
              return (
                <div key={kind} className="py-1">
                  <p className="px-3 py-1 text-[11px] font-semibold uppercase tracking-wider text-muted-foreground">
                    {groupLabel[kind]}
                  </p>
                  {items.map((r) => {
                    const i = results.indexOf(r);
                    return (
                      <button
                        key={r.kind + r.id}
                        type="button"
                        role="option"
                        aria-selected={i === active}
                        onMouseEnter={() => setActive(i)}
                        onClick={() => go(r)}
                        className={`flex w-full items-center gap-3 rounded-lg px-3 py-2 text-left ${i === active ? "bg-surface" : ""}`}
                      >
                        <Icon className="h-4 w-4 shrink-0 text-muted-foreground" />
                        <span className="min-w-0">
                          <span className="block truncate text-sm font-semibold">{r.title}</span>
                          <span className="block truncate text-xs text-muted-foreground">
                            {r.subtitle}
                          </span>
                        </span>
                      </button>
                    );
                  })}
                </div>
              );
            })
          )}
        </div>
      )}
    </div>
  );
}
