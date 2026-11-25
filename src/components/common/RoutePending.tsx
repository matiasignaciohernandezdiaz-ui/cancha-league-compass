import { Loader2 } from "lucide-react";

/** Indicador mientras se descarga el código de una ruta. */
export function RoutePending() {
  return (
    <div
      className="flex min-h-[40vh] items-center justify-center text-muted-foreground"
      role="status"
      aria-live="polite"
    >
      <Loader2 className="h-6 w-6 animate-spin" aria-hidden />
      <span className="sr-only">Cargando…</span>
    </div>
  );
}
