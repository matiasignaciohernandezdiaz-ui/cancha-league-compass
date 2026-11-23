import type { ReactNode } from "react";
import { cn } from "@/lib/utils";
export function Panel({
  title,
  action,
  children,
  className,
}: {
  title?: string;
  action?: ReactNode;
  children: ReactNode;
  className?: string;
}) {
  return (
    <section className={cn("rounded-2xl border border-border bg-card p-5 shadow-card", className)}>
      {title && (
        <div className="mb-4 flex items-center justify-between gap-2">
          <h2 className="text-lg font-bold uppercase tracking-wide">{title}</h2>
          {action}
        </div>
      )}
      {children}
    </section>
  );
}
