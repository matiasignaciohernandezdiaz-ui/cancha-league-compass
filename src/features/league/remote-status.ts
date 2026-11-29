import { createContext, useContext } from "react";
import { ApiError, statusMessage } from "@/api/errors";

/** Mensaje para la persona ante un fallo de lectura (sin detalles internos). */
export const errorText = (e: unknown) =>
  e instanceof ApiError
    ? (statusMessage[e.status] ?? statusMessage[500]!)
    : "No se pudo conectar con el servidor. Revisa tu conexión e intenta de nuevo.";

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
