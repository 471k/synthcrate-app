import { defineConfig, devices } from "@playwright/test";

/**
 * CE5 (D21): the enforced-CSP guard. The production build behind the real nginx image, with the committed report-only
 * policy rewritten to an enforced Content-Security-Policy (e2e-csp/serve.mjs, test copy only). The specs in e2e-csp/
 * fail on any violation that isn't on their named allowlist. Needs Docker and the nginx image; local only for now:
 *
 *   node node_modules/@playwright/test/cli.js test --config playwright.csp.config.ts      (or: pnpm test:csp)
 */
const port = Number(process.env.CSP_E2E_PORT ?? 18082);

export default defineConfig({
  testDir: "./e2e-csp",
  fullyParallel: false,
  forbidOnly: !!process.env.CI,
  workers: 1,
  reporter: "line",
  globalTeardown: "./e2e-csp/teardown.ts",
  use: {
    baseURL: `http://localhost:${port}`,
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
  },
  projects: [{ name: "csp-enforced", use: { ...devices["Desktop Chrome"] } }],
  webServer: {
    command: "node e2e-csp/serve.mjs",
    url: `http://localhost:${port}/`,
    reuseExistingServer: false,
    timeout: 300_000,
    stdout: "pipe",
    stderr: "pipe",
  },
});
