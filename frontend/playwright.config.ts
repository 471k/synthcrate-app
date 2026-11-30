import { defineConfig, devices } from "@playwright/test";

/**
 * E2E tests run against the Vite dev server (frontend only).
 * API calls are intercepted via Playwright route mocking — the .NET backend
 * does not need to be running during the e2e suite.
 *
 * To run against a live backend, set PLAYWRIGHT_BASE_URL=http://localhost:5173
 * and ensure `dotnet run --project SynthCrate.API` is running on port 5078.
 *
 * Small-fixes SF3 (2026-11-29): with PLAYWRIGHT_BASE_URL set, Playwright starts no server and uses that one;
 * otherwise it starts Vite on PLAYWRIGHT_PORT (default 5173) with --strictPort, so it fails loudly instead of
 * drifting to another port. Point it only at a Vite started WITHOUT VITE_DEV_AUTO_SIGNIN: the specs expect to start
 * signed out, and this config never sets that flag. CI sets neither variable, so CI still starts Vite on 5173.
 */
const baseUrlOverride = process.env.PLAYWRIGHT_BASE_URL;
const port = Number(process.env.PLAYWRIGHT_PORT ?? 5173);

export default defineConfig({
  testDir: "./e2e",
  fullyParallel: false,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 2 : 0,
  workers: 1,
  // CI keeps the html report too (never opened), so a failure or a flake leaves something to read besides
  // the one-line annotations the github reporter prints.
  reporter: process.env.CI ? [["github"], ["html", { open: "never" }]] : "html",
  use: {
    baseURL: baseUrlOverride ?? `http://localhost:${port}`,
    // CI traces the FIRST attempt and keeps it only if that attempt failed. "on-first-retry" traced the retry,
    // which for a flaky test is the attempt that passed, so the failure itself was never recorded (the
    // owner-phone-navigation tour test, flaky since #415, had no trace to read).
    trace: process.env.CI ? "retain-on-first-failure" : "on-first-retry",
    screenshot: "only-on-failure",
  },
  // Two full projects, not one — this app has no manual light/dark toggle, it renders
  // purely from `prefers-color-scheme` (see index.css), and Playwright's own default
  // color scheme is "light". A single "chromium" project here previously meant every
  // e2e run — locally and in CI — silently only ever exercised the light-mode styles;
  // the entire dark theme (most of this app's real-world traffic, since Chromium/most
  // OSes commonly default to dark) had zero coverage. That gap is exactly how a real
  // bug (an earlier version of index.css's dark-mode `@theme` block using a construct
  // Tailwind v4 silently collapses to unconditional, i.e. "dark for every visitor
  // regardless of preference") went undetected until axe-core's contrast checks were
  // added and happened to be run once under a real dark render. Two projects means
  // both states are covered on every run from now on, in CI included.
  projects: [
    {
      name: "chromium-light",
      use: { ...devices["Desktop Chrome"], colorScheme: "light" },
    },
    {
      name: "chromium-dark",
      use: { ...devices["Desktop Chrome"], colorScheme: "dark" },
    },
  ],
  webServer: baseUrlOverride
    ? undefined
    : {
        // Vite's own bin through node: works whether or not pnpm is on PATH (locally it often is only via corepack).
        command: `node node_modules/vite/bin/vite.js --port ${port} --strictPort`,
        url: `http://localhost:${port}`,
        reuseExistingServer: !process.env.CI,
        timeout: 120_000,
        stdout: "pipe",
        stderr: "pipe",
      },
});
