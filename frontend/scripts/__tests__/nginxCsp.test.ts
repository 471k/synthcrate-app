import { describe, it, expect } from "vitest";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";

// D20 (PD32, CSP1-CSP4): the SPA sends the target Content-Security-Policy as report-only, next to the enforced
// frame-ancestors header. nginx can't run in the test sandbox, so this reads the template like nginxFraming.test.ts.
const root = resolve(import.meta.dirname, "../..");
const template = readFileSync(resolve(root, "nginx.conf.template"), "utf8");
const dockerfile = readFileSync(resolve(root, "Dockerfile"), "utf8");

function block(selector: string): string {
  const start = template.indexOf(`location ${selector} {`);
  expect(start, `location ${selector}`).toBeGreaterThanOrEqual(0);
  let depth = 0;
  for (let i = template.indexOf("{", start); i < template.length; i++) {
    if (template[i] === "{") depth++;
    if (template[i] === "}") depth--;
    if (depth === 0) return template.slice(start, i + 1);
  }
  throw new Error(`unterminated block ${selector}`);
}

/** The report-only policy of a block, as a directive → sources map. */
function reportOnlyPolicy(b: string): Map<string, string[]> {
  const match = /add_header Content-Security-Policy-Report-Only "([^"]+)" always;/.exec(b);
  expect(match, "report-only header").not.toBeNull();
  return new Map(match![1].split(";").map((d) => d.trim()).filter(Boolean).map((d) => {
    const [name, ...sources] = d.split(/\s+/);
    return [name, sources] as [string, string[]];
  }));
}

const SPA = ["/", "~ ^/(artist|track|release|genre|charts)/[^/]+/?$"];

// CSP2, the target policy (empty envsubst values drop out of the source lists).
const EXPECTED: Record<string, string[]> = {
  "default-src": ["'self'"],
  "script-src": ["'self'", "https://accounts.google.com/gsi/client", "https://appleid.cdn-apple.com"],
  "style-src": ["'self'", "https://accounts.google.com/gsi/style"],
  // PD47 (a), D21: injected <style> elements (sonner, Google sign-in, Radix's scroll lock) are allowed; style="" attributes
  // stay blocked because style-src itself has no 'unsafe-inline'.
  "style-src-elem": ["'self'", "'unsafe-inline'", "https://accounts.google.com/gsi/style"],
  "img-src": ["'self'", "data:", "blob:", "${CSP_IMAGE_ORIGINS}", "https://*.tile.openstreetmap.org"],
  "font-src": ["'self'"],
  "connect-src": ["'self'", "${CSP_UPLOAD_ORIGINS}", "https://accounts.google.com/gsi/"],
  // D32 (PD49): 'self' for the email preview, which the app now loads from /api/v1/notifications/{id}/preview?t= in a
  // sandboxed frame (an iframe src, unlike the old srcdoc, is governed by frame-src). The preview sends its own policy.
  "frame-src": ["'self'", "https://accounts.google.com/gsi/", "https://appleid.apple.com"],
  "media-src": ["'self'", "${CSP_MEDIA_ORIGINS}"],
  "object-src": ["'none'"],
  "base-uri": ["'self'"],
  "form-action": ["'self'", "https://appleid.apple.com"],
  "report-uri": ["/api/v1/csp-reports"],
};

describe("nginx report-only Content-Security-Policy", () => {
  it.each(SPA)("%s sends the target policy as report-only, with every CSP2 directive", (selector) => {
    const policy = reportOnlyPolicy(block(selector));
    expect([...policy.keys()].sort()).toEqual(Object.keys(EXPECTED).sort());
    for (const [directive, sources] of Object.entries(EXPECTED)) expect(policy.get(directive), directive).toEqual(sources);
  });

  // PD47 (a): a hash or nonce in style-src-elem would make browsers ignore its 'unsafe-inline', silently re-blocking
  // the injected stylesheets; and style-src must never gain 'unsafe-inline' (that would allow style attributes).
  it.each(SPA)("%s allows inline <style> elements only, never style attributes (PD47)", (selector) => {
    const policy = reportOnlyPolicy(block(selector));
    expect(policy.get("style-src")).not.toContain("'unsafe-inline'");
    for (const source of policy.get("style-src-elem") ?? []) expect(source).not.toMatch(/^'(sha256|sha384|sha512|nonce)-/);
  });

  // CE4 (D21): in headed Chrome, a policy with report-to delivered no report in 120 s (relative or absolute endpoint),
  // and Chrome ignores report-uri when report-to is present; report-uri alone delivered at once. Reports go through
  // report-uri only until Reporting API delivery is verified.
  it.each(SPA)("%s reports through report-uri only, with no report-to or Reporting-Endpoints (CE4)", (selector) => {
    const b = block(selector);
    expect(reportOnlyPolicy(b).has("report-to")).toBe(false);
    expect(b).not.toContain("Reporting-Endpoints");
  });

  it.each(SPA)("%s still enforces frame-ancestors 'none' and X-Frame-Options DENY (CSP3)", (selector) => {
    const b = block(selector);
    expect(b).toContain(`add_header Content-Security-Policy "frame-ancestors 'none'" always;`);
    expect(b).toContain("add_header X-Frame-Options DENY always;");
  });

  it("puts the report-only policy on the SPA locations only", () => {
    for (const selector of ["/assets/", "/api/", "~ ^/api/v1/notifications/[0-9a-fA-F-]+/preview$", "/hubs/", "/hangfire", "~ ^/embed/(track|release)/([^/]+)/?$", "/embed/",
      "= /robots.txt", "^~ /sitemaps/", "= /sitemap.xml", "@seo_shell"]) {
      expect(block(selector), selector).not.toContain("Content-Security-Policy-Report-Only");
    }
  });

  it("defaults both origin variables to empty in the image, so envsubst always resolves them (CSP4)", () => {
    expect(dockerfile).toMatch(/CSP_IMAGE_ORIGINS=""/);
    expect(dockerfile).toMatch(/CSP_UPLOAD_ORIGINS=""/);
  });
});
