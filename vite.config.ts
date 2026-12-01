// @lovable.dev/vite-tanstack-config already includes the following — do NOT add them manually
// or the app will break with duplicate plugins:
//   - TanStack devtools (dev-only, first), tanstackStart, viteReact, tailwindcss, tsConfigPaths,
//     nitro (build-only using cloudflare as a default target), VITE_* env injection, @ path alias,
//     React/TanStack dedupe, error logger plugins, and sandbox detection (port/host/strictPort).
// Never set ssr.external or resolve.external: the Worker has no runtime module resolution, so
// the build fails. Never add compression (compressPublicAssets, vite-plugin-compression):
// hosting already compresses at the edge.
// You can pass additional config via defineConfig({ vite: { ... }, etc... }) if needed.
import { defineConfig } from "@lovable.dev/vite-tanstack-config";
import { devProxy } from "./src/api/dev-proxy";

export default defineConfig({
  tanstackStart: {
    // Redirect TanStack Start's bundled server entry to src/server.ts (our SSR error wrapper).
    // nitro/vite builds from this
    server: { entry: "server" },
  },
  // /api/v1 → backend local (mismo origen para las cookies de sesión). Solo afecta a `vite dev`.
  // Con el backend local conectado solo se escucha en este equipo: el proxy no debe exponer la API en la red.
  vite: {
    server: {
      proxy: devProxy(process.env),
      // Archivos estáticos en desarrollo; las páginas reciben las suyas en src/server.ts.
      headers: { "X-Content-Type-Options": "nosniff" },
      ...(process.env["CANCHAPRO_API_PROXY"] ? { host: "localhost" } : {}),
    },
  },
});
