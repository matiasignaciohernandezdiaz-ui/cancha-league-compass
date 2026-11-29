import { createContext, useContext } from "react";

/** Estado de las lecturas del backend en modo api ("ready" siempre en modo demo). */
export interface RemoteStatus {
  status: "loading" | "error" | "ready";
  /** Mensaje para la persona (sin detalles internos). */
  error?: string | undefined;
  retry(): void;
}

export const RemoteStatusContext = createContext<RemoteStatus>({
  status: "ready",
  retry: () => {},
});
export const useRemoteStatus = () => useContext(RemoteStatusContext);
