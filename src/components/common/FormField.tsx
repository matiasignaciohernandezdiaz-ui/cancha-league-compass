import type { ReactNode } from "react";
import { Label } from "@/components/ui/label";
export function FormField({
  label,
  error,
  htmlFor,
  children,
  className,
}: {
  label: string;
  error?: string | undefined;
  htmlFor?: string;
  children: ReactNode;
  className?: string;
}) {
  return (
    <div className={className ? `space-y-1.5 ${className}` : "space-y-1.5"}>
      <Label
        htmlFor={htmlFor}
        className="text-xs font-semibold uppercase tracking-wider text-muted-foreground"
      >
        {label}
      </Label>
      {children}
      {error && (
        <p
          role="alert"
          className="text-xs font-medium text-[color-mix(in_oklch,var(--destructive)_65%,white)]"
        >
          {error}
        </p>
      )}
    </div>
  );
}
