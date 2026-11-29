import { CloudOff, Loader2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import type { ServerState } from "@/features/league/server-data";

/** Carga o error de una lectura del servidor dentro de un panel; `null` cuando hay datos. */
export function ServerNotice({ state }: { state: ServerState }) {
  if (state.error)
    return (
      <div role="alert" className="flex flex-col items-center gap-3 py-8 text-center">
        <CloudOff className="h-6 w-6 text-muted-foreground" aria-hidden />
        <p className="text-sm text-muted-foreground">{state.error}</p>
        <Button size="sm" variant="outline" onClick={state.retry}>
          Reintentar
        </Button>
      </div>
    );
  if (state.loading)
    return (
      <div className="flex justify-center py-8 text-muted-foreground" role="status">
        <Loader2 className="h-5 w-5 animate-spin" aria-hidden />
        <span className="sr-only">Cargando…</span>
      </div>
    );
  return null;
}
