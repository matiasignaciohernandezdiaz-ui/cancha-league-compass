import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { toast } from "sonner";
import { apiConfig, type DataSource } from "@/api/config";
import type { UserDto } from "@/api/contracts";
import { statusMessage } from "@/api/errors";
import { createSession, type Session } from "@/api/session";
import { AuthContext, DEMO_AUTH, restoreSession, type AuthState } from "./auth-state";

let defaultSession: Session | undefined;
const appSession = () => (defaultSession ??= createSession());

/** Provee la sesión: la de demostración o la real del backend (ver auth-state.ts). */
export function AuthProvider({
  children,
  mode = apiConfig.dataSource,
  session,
}: {
  children: ReactNode;
  mode?: DataSource;
  /** Inyectable en pruebas; por defecto, una única sesión para toda la aplicación. */
  session?: Session;
}) {
  if (mode === "demo")
    return <AuthContext.Provider value={DEMO_AUTH}>{children}</AuthContext.Provider>;
  return <ApiAuthProvider session={session ?? appSession()}>{children}</ApiAuthProvider>;
}

function ApiAuthProvider({ children, session }: { children: ReactNode; session: Session }) {
  const [user, setUser] = useState<UserDto | undefined>(session.user);
  const [status, setStatus] = useState<"loading" | "ready">("loading");
  // Distingue el cierre de sesión pedido por la persona de una sesión que expiró.
  const leaving = useRef(false);

  useEffect(() => {
    let previous = session.user;
    const stop = session.subscribe((next) => {
      if (previous && !next && !leaving.current) toast.error(statusMessage[401]);
      previous = next;
      setUser(next);
    });
    let alive = true;
    void restoreSession(session).finally(() => {
      if (alive) setStatus("ready");
    });
    return () => {
      alive = false;
      stop();
    };
  }, [session]);

  const value = useMemo<AuthState>(
    () => ({
      mode: "api",
      status,
      user,
      http: session.http,
      login: (email, password) => session.login(email, password),
      logout: async () => {
        leaving.current = true;
        try {
          await session.logout();
        } finally {
          leaving.current = false;
        }
      },
    }),
    [session, status, user],
  );
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}
