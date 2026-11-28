import { describe, it, expect } from "vitest";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";

// Risk-areas P6.6: only /embed/track|release may be framed. nginx can't run in the test sandbox, so this reads the
// template and checks each location block's framing headers.
const template = readFileSync(resolve(import.meta.dirname, "../../nginx.conf.template"), "utf8");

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

describe("nginx framing rules", () => {
  it("lets the embed shell be framed anywhere", () => {
    const embed = block("~ ^/embed/(track|release)/([^/]+)/?$");
    expect(embed).toContain(`Content-Security-Policy "frame-ancestors *"`);
    expect(embed).not.toContain("X-Frame-Options");
    expect(embed).toContain("/api/v1/public/embed/$1/$2");
  });

  it("denies framing on the SPA, the crawler shell and any other /embed/ path", () => {
    for (const selector of ["/", "~ ^/(artist|track|release|genre|charts)/[^/]+/?$", "/embed/"]) {
      const b = block(selector);
      expect(b, selector).toContain("X-Frame-Options DENY");
      expect(b, selector).toContain(`Content-Security-Policy "frame-ancestors 'none'"`);
    }
  });

  it("sends every public catalog page's crawlers to the API shell", () => {
    const shell = block("@seo_shell");
    for (const type of ["creator", "track", "release", "genre", "chart"]) expect(shell).toContain(`/api/v1/public/seo-shell/${type}/$1`);
  });

  it("proxies robots.txt and the sitemap shards to the API", () => {
    expect(block("= /robots.txt")).toContain("proxy_pass");
    expect(block("^~ /sitemaps/")).toContain("proxy_pass");
  });

  it("falls back to a static robots.txt with the same rules when the API cannot answer", () => {
    expect(block("= /robots.txt")).toContain("error_page 500 502 503 504 = @robots_fallback");
    const fallback = block("@robots_fallback");
    for (const path of ["/api/", "/hubs/", "/hangfire"]) expect(fallback).toContain(`Disallow: ${path}`);
  });

  it("keeps any other /embed/ path out of the index", () => {
    expect(block("/embed/")).toContain("add_header X-Robots-Tag $robots_tag always");
    // The $robots_tag map line that lists the embed prefix answers "noindex, nofollow".
    expect(template).toMatch(/\|embed\|[^\n]*"noindex, nofollow";/);
  });
});
