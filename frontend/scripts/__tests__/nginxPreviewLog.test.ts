import { describe, it, expect } from "vitest";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";

// D32 (PD49, EP6): the email preview URL carries a single-use link token in its query (?t=). nginx must proxy it like
// any API path but never write the query to a log line. nginx can't run in the test sandbox, so this reads the template
// like nginxCsp.test.ts (the run report has the `nginx -t` command and a live log check).
const root = resolve(import.meta.dirname, "../..");
const template = readFileSync(resolve(root, "nginx.conf.template"), "utf8").replace(/\r\n/g, "\n");
const PREVIEW = "~ ^/api/v1/notifications/[0-9a-fA-F-]+/preview$";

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

const directives = (b: string) => b.split("\n").map((l) => l.trim()).filter((l) => l && !l.startsWith("#") && !l.startsWith("location") && l !== "}");

describe("nginx keeps preview link tokens out of its logs (EP6)", () => {
  it("has a preview location that matches the preview path only", () => {
    const pattern = new RegExp(PREVIEW.slice(2));
    expect(pattern.test("/api/v1/notifications/0b1c2d3e-0000-4000-8000-000000000001/preview")).toBe(true);
    expect(pattern.test("/api/v1/notifications/0b1c2d3e-0000-4000-8000-000000000001/preview-link")).toBe(false);
    expect(pattern.test("/api/v1/notifications")).toBe(false);
    expect(block(PREVIEW)).toBeTruthy();
  });

  it("logs the preview with a format that records the path, never the query or the client address", () => {
    expect(block(PREVIEW)).toContain("access_log /var/log/nginx/access.log preview_no_query;");
    const format = /log_format preview_no_query '([^']+)';/.exec(template);
    expect(format, "log_format preview_no_query").not.toBeNull();
    const fields = format![1];
    expect(fields).toContain("$uri");
    for (const leaky of ["$args", "$query_string", "$request_uri", "$arg_", "$remote_addr", "$http_x_forwarded_for", "$http_referer"]) {
      expect(fields, leaky).not.toContain(leaky);
    }
    // $request is the whole request line, query included; $request_method and $request_time are fine.
    expect(fields).not.toMatch(/\$request(?![_a-z])/);
  });

  it("keeps only crit in the preview's error log (error lines quote the request line with its query)", () => {
    expect(block(PREVIEW)).toContain("error_log /var/log/nginx/error.log crit;");
  });

  it("proxies the preview exactly like the /api/ location", () => {
    const proxy = (b: string) => directives(b).filter((d) => d.startsWith("proxy_") || d.startsWith("add_header"));
    expect(proxy(block(PREVIEW))).toEqual(proxy(block("/api/")));
  });

  it("sends no Content-Security-Policy of its own: the API sets the preview's policy", () => {
    expect(block(PREVIEW)).not.toContain("Content-Security-Policy");
  });
});
