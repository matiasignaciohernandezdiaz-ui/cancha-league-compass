// Genera las tablas del contrato (docs/api/CONTRATO-API.md) desde el código, para que la
// documentación no se desincronice. Un test compara el documento con esta salida.
import { allRoles, roleLabel } from "@/features/league/permissions";
import { ACTION_LABEL, AUTHORIZATION_MATRIX, type Grant } from "./authorization";
import { API_PREFIX, ENDPOINTS } from "./endpoints";

export const BEGIN = "<!-- GENERADO:INICIO (no editar a mano: src/api/contract-doc.ts) -->";
export const END = "<!-- GENERADO:FIN -->";

const grantText: Record<Grant, string> = {
  si: "Sí",
  propio: "Su equipo",
  asignado: "Asignado",
  no: "—",
};

export function renderContractTables(): string {
  const out: string[] = [BEGIN, "", "## Endpoints", ""];
  const modules = [...new Set(ENDPOINTS.map((e) => e.module))];
  for (const m of modules) {
    out.push(
      `### ${m}`,
      "",
      "| Método | Ruta | Descripción | Permiso | Propiedad |",
      "|---|---|---|---|---|",
    );
    for (const e of ENDPOINTS.filter((x) => x.module === m))
      out.push(
        `| ${e.method} | \`${API_PREFIX}${e.path}\` | ${e.summary} | \`${e.permission}\` | ${e.ownership ?? "—"} |`,
      );
    out.push("");
  }
  out.push(
    "## Matriz de autorización",
    "",
    `| Acción | ${allRoles.map((r) => roleLabel[r]).join(" | ")} |`,
    `|---|${allRoles.map(() => "---").join("|")}|`,
  );
  for (const [action, row] of Object.entries(AUTHORIZATION_MATRIX))
    out.push(
      `| ${ACTION_LABEL[action as keyof typeof ACTION_LABEL]} (\`${action}\`) | ${allRoles.map((r) => grantText[row[r]]).join(" | ")} |`,
    );
  out.push("", END);
  return out.join("\n");
}
