// Estado de la sesión de la aplicación según la fuente de datos:
//   - demo: el usuario se elige en "Ingresar" y vive en el store (sin contraseñas ni tokens).
//   - api: sesión real con el backend (src/api/session.ts). El access token solo está en memoria; al
//     cargar o recargar la página se recupera con la cookie de refresh y se confirma con /auth/me.
import { createContext, useContext } from "react";
import type { UserDto } from "@/api/contracts";
import type { Session } from "@/api/session";
import type { HttpClient } from "@/api/http";

export type AuthState =
  | { mode: "demo" }
  | {
      mode: "api";
      /** "loading" mientras se intenta recuperar la sesión al iniciar. */
      status: "loading" | "ready";
      user: UserDto | undefined;
      /** Cliente HTTP de la sesión (Bearer en memoria y renovación ante 401). */
      http: HttpClient;
      login(email: string, password: string): Promise<UserDto>;
      logout(): Promise<void>;
    };

export const DEMO_AUTH: AuthState = { mode: "demo" };
export const AuthContext = createContext<AuthState>(DEMO_AUTH);

export const useAuth = () => useContext(AuthContext);

// Una recuperación por sesión, aunque el efecto se ejecute dos veces (StrictMode, remontajes).
const restores = new WeakMap<Session, Promise<void>>();
export function restoreSession(session: Session): Promise<void> {
  let p = restores.get(session);
  if (!p) {
    p = session.refresh().then(async (ok) => {
      if (ok) await session.http.request<UserDto>("GET", "/auth/me").catch(() => undefined);
    });
    restores.set(session, p);
  }
  return p;
}
