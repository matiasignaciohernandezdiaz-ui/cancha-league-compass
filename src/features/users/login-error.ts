import { ApiError, statusMessage } from "@/api/errors";

/**
 * Mensaje de error del ingreso. En un 401 se muestra el texto del backend, que es el mismo para correo
 * inexistente, contraseña errónea, cuenta inactiva o bloqueada (no revela cuál fue).
 */
export function loginError(error: unknown): string {
  if (!(error instanceof ApiError))
    return "No se pudo conectar con el servidor. Revisa tu conexión e intenta de nuevo.";
  if (error.status === 429 || error.status >= 500)
    return statusMessage[error.status] ?? statusMessage[500]!;
  return error.problem.title;
}
