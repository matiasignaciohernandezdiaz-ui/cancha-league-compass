// Formato de errores de la API: ProblemDetails (RFC 9457), el estándar de ASP.NET Core.
// Validación (400): ValidationProblemDetails con `errors: { campo: ["mensaje", ...] }`.

export interface ProblemDetails {
  type?: string;
  title: string;
  status: number;
  detail?: string;
  instance?: string;
  /** Solo en errores de validación: mensajes por campo (nombres en camelCase, como los DTO). */
  errors?: Record<string, string[]>;
  /** Id de correlación para soporte (no contiene datos personales). */
  traceId?: string;
}

/** Error de la API ya interpretado para la interfaz. */
export class ApiError extends Error {
  readonly status: number;
  readonly problem: ProblemDetails;
  constructor(problem: ProblemDetails) {
    super(problem.detail ?? problem.title);
    this.name = "ApiError";
    this.status = problem.status;
    this.problem = problem;
  }
  get isValidation() {
    return this.status === 400 && !!this.problem.errors;
  }
  get isUnauthorized() {
    return this.status === 401;
  }
  get isForbidden() {
    return this.status === 403;
  }
}

/** Mensajes en español para los códigos HTTP habituales (sin revelar detalles internos). */
export const statusMessage: Record<number, string> = {
  400: "Revisa los datos enviados.",
  401: "Tu sesión expiró. Vuelve a ingresar.",
  403: "No tienes permiso para realizar esta acción.",
  404: "El elemento ya no existe.",
  409: "El elemento fue modificado por otra persona. Recarga e intenta de nuevo.",
  413: "El contenido enviado es demasiado grande. Usa una imagen más liviana.",
  422: "La operación no cumple las reglas de la liga.",
  429: "Demasiadas solicitudes. Espera un momento.",
  500: "Error del servidor. Intenta más tarde.",
};

/**
 * Convierte los errores por campo de la API al formato que ya usan los formularios
 * (`Errors<T>`: un mensaje por campo), para reutilizar la misma interfaz.
 */
export function toFieldErrors<T>(problem: ProblemDetails): Partial<Record<keyof T, string>> {
  const out: Partial<Record<keyof T, string>> = {};
  for (const [field, messages] of Object.entries(problem.errors ?? {})) {
    const key = (field.charAt(0).toLowerCase() + field.slice(1)) as keyof T;
    if (messages[0]) out[key] = messages[0];
  }
  return out;
}

/** Crea un ProblemDetails a partir de una respuesta sin cuerpo válido. */
export function fallbackProblem(status: number): ProblemDetails {
  return { title: statusMessage[status] ?? "Error inesperado.", status };
}
