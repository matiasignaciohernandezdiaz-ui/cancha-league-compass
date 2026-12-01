import { describe, expect, it } from "vitest";
import { withSecurityHeaders } from "./security-headers";

const URL_APP = "https://canchapro.netlify.app/equipos";
const apply = (
  res: Response,
  url = URL_APP,
  o: { dev: boolean; apiUrl?: string } = { dev: false },
) => withSecurityHeaders(res, url, o);

describe("cabeceras de seguridad", () => {
  it("añade CSP, anti-clickjacking y nosniff sin alterar la respuesta", async () => {
    const res = apply(
      new Response("hola", { status: 404, headers: { "content-type": "text/html" } }),
    );
    expect(res.status).toBe(404);
    expect(await res.text()).toBe("hola");
    expect(res.headers.get("content-type")).toBe("text/html");
    expect(res.headers.get("x-frame-options")).toBe("DENY");
    expect(res.headers.get("x-content-type-options")).toBe("nosniff");
    expect(res.headers.get("content-security-policy")).toContain("frame-ancestors 'none'");
  });

  it("conserva redirecciones, respuestas sin cuerpo y cookies múltiples", () => {
    const h = new Headers({ location: "/ingresar" });
    h.append("set-cookie", "a=1");
    h.append("set-cookie", "b=2");
    const res = apply(new Response(null, { status: 302, headers: h }));
    expect([res.status, res.headers.get("location")]).toEqual([302, "/ingresar"]);
    expect(res.headers.getSetCookie()).toEqual(["a=1", "b=2"]);
    expect(apply(new Response(null, { status: 304 })).status).toBe(304);
  });

  it("los WebSocket solo se permiten en desarrollo", () => {
    const csp = (dev: boolean) =>
      apply(new Response(""), URL_APP, { dev }).headers.get("content-security-policy")!;
    expect(csp(true)).toContain("ws:");
    expect(csp(false)).toContain("connect-src 'self';");
  });

  it("permite únicamente el origen del backend configurado", () => {
    const csp = (apiUrl: string) =>
      apply(new Response(""), URL_APP, { dev: false, apiUrl }).headers.get(
        "content-security-policy",
      )!;
    expect(csp("https://api.liga.cl/api/v1")).toContain("connect-src 'self' https://api.liga.cl;");
    expect(csp("/api/v1")).toContain("connect-src 'self';");
  });

  it("el marco solo se permite en el editor de Lovable", () => {
    const frame = (url: string) => apply(new Response(""), url).headers.get("x-frame-options");
    expect(frame("https://x.lovableproject.com/")).toBeNull();
    expect(frame("https://lovable.app.malicioso.test/")).toBe("DENY");
    expect(frame("https://malovable.app/")).toBe("DENY");
  });
});
