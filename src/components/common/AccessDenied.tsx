import { Link } from "@tanstack/react-router";
import { ArrowLeft, LogIn, ShieldOff } from "lucide-react";
import { Button } from "@/components/ui/button";

/** Pantalla de acceso denegado (mismo patrón que "no encontrado" de los perfiles). */
export function AccessDenied({
  message = "Tu usuario no tiene permiso para ver esta sección.",
  showLogin = false,
}: {
  message?: string;
  showLogin?: boolean;
}) {
  return (
    <div className="mx-auto flex max-w-xl flex-col items-center py-20 text-center">
      <ShieldOff className="h-12 w-12 text-muted-foreground" />
      <h1 className="mt-4 text-3xl font-bold uppercase">Acceso denegado</h1>
      <p className="mt-1 text-sm text-muted-foreground">{message}</p>
      <div className="mt-6 flex flex-wrap justify-center gap-2">
        <Button asChild variant="outline" className="border-border">
          <Link to="/">
            <ArrowLeft /> Panel principal
          </Link>
        </Button>
        {showLogin && (
          <Button asChild>
            <Link to="/ingresar">
              <LogIn /> Cambiar de usuario
            </Link>
          </Button>
        )}
      </div>
    </div>
  );
}
