import type { LucideIcon } from "lucide-react";
import { Panel } from "./Panel";
export function ModulePlaceholder({ icon: Icon, items }: { icon: LucideIcon; items: string[] }) {
  return (
    <Panel className="pitch-lines">
      <div className="flex flex-col items-center py-14 text-center">
        <div className="grid h-16 w-16 place-items-center rounded-2xl bg-gradient-brand shadow-glow">
          <Icon className="h-8 w-8 text-primary-foreground" />
        </div>
        <h2 className="mt-5 text-2xl font-bold uppercase">Módulo en construcción</h2>
        <p className="mt-1 text-sm text-muted-foreground">
          Este módulo se desarrollará en la siguiente etapa e incluirá:
        </p>
        <div className="mt-5 flex max-w-xl flex-wrap justify-center gap-2">
          {items.map((i) => (
            <span
              key={i}
              className="rounded-full border border-border bg-surface px-3 py-1 text-xs text-muted-foreground"
            >
              {i}
            </span>
          ))}
        </div>
      </div>
    </Panel>
  );
}
