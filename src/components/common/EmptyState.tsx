import type { LucideIcon } from "lucide-react";
import type { ReactNode } from "react";
export function EmptyState({
  icon: Icon,
  title,
  description,
  action,
}: {
  icon: LucideIcon;
  title: string;
  description?: string;
  action?: ReactNode;
}) {
  return (
    <div className="pitch-lines flex flex-col items-center rounded-2xl border border-dashed border-border bg-card px-4 py-14 text-center">
      <Icon className="h-12 w-12 text-muted-foreground" />
      <h2 className="mt-4 text-2xl font-bold uppercase">{title}</h2>
      {description && <p className="mt-1 text-sm text-muted-foreground">{description}</p>}
      {action && <div className="mt-5">{action}</div>}
    </div>
  );
}
