import { existsSync } from "node:fs";
import path from "node:path";
import { defineConfig } from "@playwright/test";
import base from "./playwright.config";

/**
 * D67: a few browser tests on the built site (`dist`, served by `vite preview`). The main suite runs on the dev server,
 * where modules load one by one and slowly, there is one big chunk graph instead of the lazy chunks a visitor gets, and
 * no service worker. That order hid a real bug: Back returned to the wrong place in every list.
 *
 *   pnpm build && pnpm test:e2e:built
 *
 * Keep it small. A file joins this list only if it can catch something the dev server hides: load order, lazy chunks,
 * the service worker. Everything else belongs in the main suite alone.
 *
 * PLAYWRIGHT_BUILT_PORT moves it off 4173, which Windows can reserve for itself (`netsh interface ipv4 show
 * excludedportrange protocol=tcp`).
 */
const SPECS = ["scroll-restoration", "critical-path", "public-header-footer", "preview-player", "home-front"];

const port = Number(process.env.PLAYWRIGHT_BUILT_PORT ?? 4173);

if (!existsSync(path.join(import.meta.dirname, "dist", "index.html"))) {
  throw new Error("There is no built site to test: frontend/dist/index.html is missing. Run `pnpm build` first.");
}

// Spread, not `defineConfig(base, {...})`: that form adds this web server to the dev one instead of replacing it.
export default defineConfig({
  ...base,
  testMatch: SPECS.map((name) => `${name}.spec.ts`),
  // Its own folders: Playwright empties them when it starts, and CI still wants the main suite's.
  outputDir: "./test-results-built",
  reporter: process.env.CI ? [["github"], ["html", { open: "never", outputFolder: "playwright-report-built" }]] : "line",
  use: { ...base.use, baseURL: `http://localhost:${port}` },
  webServer: {
    command: `node node_modules/vite/bin/vite.js preview --port ${port} --strictPort`,
    url: `http://localhost:${port}`,
    // Never reuse one: a server left from an earlier run, or another project's, is not this build.
    reuseExistingServer: false,
    timeout: 60_000,
    stdout: "pipe",
    stderr: "pipe",
  },
});
