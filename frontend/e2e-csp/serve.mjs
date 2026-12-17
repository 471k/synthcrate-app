// CE5 (D21): the server for the csp-enforced Playwright project. It builds the app into dist-csp/, rewrites the committed
// nginx template so the report-only policy is ENFORCED (this copy only; the committed template stays report-only), and
// runs the real nginx image with them in the foreground. Playwright starts it (playwright.csp.config.ts) and the global
// teardown removes the container.
//
// Env: CSP_E2E_PORT (default 18082; 8081 is Windows-reserved here), CSP_E2E_SKIP_BUILD=1 to reuse dist-csp/.
import { execFileSync, spawn } from "node:child_process";
import { mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

export const CONTAINER = "synthcrate-csp-e2e";
const IMAGE = "nginxinc/nginx-unprivileged:1.27-alpine";
const root = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const port = process.env.CSP_E2E_PORT ?? "18082";

/**
 * The committed template with each SPA location's report-only policy turned into the one enforced
 * Content-Security-Policy, frame-ancestors 'none' merged in (the shape the enforcement run will ship).
 */
export function enforcePolicy(template) {
  const framing = /\s*add_header Content-Security-Policy "frame-ancestors 'none'" always;/g;
  const reportOnly = /add_header Content-Security-Policy-Report-Only "([^"]+)" always;/g;
  const found = template.match(reportOnly)?.length ?? 0;
  if (found !== 2) throw new Error(`expected 2 report-only policies in the template, found ${found}`);
  const withoutFraming = template.replace(framing, (m, offset) => {
    // Only the framing headers that sit in a location with a report-only policy (the embed keeps its own).
    const next = template.indexOf("Content-Security-Policy-Report-Only", offset);
    const close = template.indexOf("\n    }", offset);
    return next !== -1 && next < close ? "" : m;
  });
  return withoutFraming.replace(reportOnly, (_m, policy) =>
    `add_header Content-Security-Policy "${policy}; frame-ancestors 'none'" always;`);
}

function main() {
  if (process.env.CSP_E2E_SKIP_BUILD !== "1") {
    execFileSync(process.execPath, [join(root, "node_modules/vite/bin/vite.js"), "build", "--outDir", "dist-csp", "--emptyOutDir"], {
      cwd: root,
      stdio: "inherit",
      // Placeholder client ids, so both sign-in buttons render (Google's and Apple's scripts are stubbed by the spec).
      env: { ...process.env, VITE_GOOGLE_CLIENT_ID: "csp-e2e.apps.googleusercontent.com", VITE_APPLE_CLIENT_ID: "csp.e2e.client" },
    });
  }

  const dir = mkdtempSync(join(tmpdir(), "synthcrate-csp-"));
  const templatePath = join(dir, "default.conf.template");
  writeFileSync(templatePath, enforcePolicy(readFileSync(join(root, "nginx.conf.template"), "utf8")));

  try { execFileSync("docker", ["rm", "-f", CONTAINER], { stdio: "ignore" }); } catch { /* none running */ }
  const nginx = spawn("docker", [
    "run", "--rm", "--name", CONTAINER, "-p", `${port}:8080`,
    // Every /api request is answered by page.route in the spec; the upstream only has to resolve for nginx to start.
    "-e", "BACKEND_HOST=127.0.0.1", "-e", "BACKEND_PORT=9", "-e", "IS_STAGING=",
    "-e", "CSP_IMAGE_ORIGINS=https://cdn.example.com", "-e", "CSP_UPLOAD_ORIGINS=https://*.r2.cloudflarestorage.com",
    "-e", "CSP_MEDIA_ORIGINS=https://*.r2.cloudflarestorage.com",
    "-v", `${templatePath}:/etc/nginx/templates/default.conf.template:ro`,
    "-v", `${join(root, "dist-csp")}:/usr/share/nginx/html:ro`,
    IMAGE,
  ], { stdio: "inherit", env: { ...process.env, MSYS_NO_PATHCONV: "1" } });

  const stop = () => {
    try { execFileSync("docker", ["rm", "-f", CONTAINER], { stdio: "ignore" }); } catch { /* already gone */ }
    process.exit(0);
  };
  process.on("SIGINT", stop);
  process.on("SIGTERM", stop);
  nginx.on("exit", (code) => process.exit(code ?? 0));
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
