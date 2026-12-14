import { describe, it, expect } from "vitest";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";

// D54 (PD121, PD124, PD125): nginx writes no client address and no query string, for any request: one path-only
// access-log format for the whole server, and an error log at crit (error-level lines name the client and quote the
// request with its query). nginx can't run in the test sandbox, so this reads the template like
// nginxPreviewLog.test.ts; the run report has the `nginx -t` command and a live log check.
const root = resolve(import.meta.dirname, "../..");
const template = readFileSync(resolve(root, "nginx.conf.template"), "utf8").replace(/\r\n/g, "\n");
const lines = template.split("\n").map((l) => l.trim()).filter((l) => l && !l.startsWith("#"));

/** The directives written directly in the server block, not inside one of its locations. */
function serverLevelLines(): string[] {
  const found: string[] = [];
  let depth = 0;
  let inServer = false;
  for (const line of lines) {
    if (line === "server {") {
      inServer = true;
      depth = 1;
      continue;
    }
    if (!inServer) continue;
    const before = depth;
    // ${NAME} placeholders are balanced, so they don't change the depth.
    depth += (line.match(/{/g) ?? []).length - (line.match(/}/g) ?? []).length;
    if (before === 1 && depth === 1) found.push(line);
    if (depth === 0) break;
  }
  return found;
}

function formatFields(name: string): string {
  const format = new RegExp(`log_format ${name} '([^']+)';`).exec(template);
  expect(format, `log_format ${name}`).not.toBeNull();
  return format![1];
}

describe("nginx logs the path only, for every request (PD121, PD124)", () => {
  it.each([
    ["/search?q=x", "/search"],
    ["/api/v1/tracks?genre=house&page=2", "/api/v1/tracks"],
    ["/discover", "/discover"],
    ["/search?q=a?b", "/search"],
    ["/?q=x", "/"],
  ])("maps %s to %s", (requestUri, expected) => {
    const map = /map \$request_uri \$request_path \{\s*~(\S+)\s+\$path;\s*\}/.exec(template);
    expect(map, "map $request_uri $request_path").not.toBeNull();
    expect(new RegExp(map![1]).exec(requestUri)?.groups?.path).toBe(expected);
  });

  it("records the path and none of the fields that hold a query, an address, a referrer or a user agent", () => {
    const fields = formatFields("path_only");
    expect(fields).toContain("$request_path");
    for (const leaky of [
      "$args", "$query_string", "$request_uri", "$arg_", "$remote_addr", "$binary_remote_addr", "$realip_remote_addr",
      "$http_x_forwarded_for", "$http_x_real_ip", "$http_referer", "$http_user_agent",
    ]) {
      expect(fields, leaky).not.toContain(leaky);
    }
    // $request is the whole request line, query included; $request_method, $request_path and $request_time are fine.
    expect(fields).not.toMatch(/\$request(?![_a-z])/);
  });

  it("sets it once for the whole server, and no location goes back to another format", () => {
    expect(serverLevelLines().filter((l) => l.startsWith("access_log")))
      .toEqual(["access_log /var/log/nginx/access.log path_only;"]);
    const accessLogs = lines.filter((l) => l.includes("access_log "));
    expect(accessLogs.length).toBeGreaterThan(0);
    for (const line of accessLogs) {
      expect(line).toMatch(/^access_log \/var\/log\/nginx\/access\.log (path_only|preview_no_query);$/);
    }
    expect(lines.filter((l) => /^(access_log|log_format)\b.*\bmain\b/.test(l))).toEqual([]);
  });
});

describe("nginx's error log keeps only crit (PD125)", () => {
  it("is set once for the whole server, and every error_log in the template is at crit", () => {
    expect(serverLevelLines().filter((l) => l.startsWith("error_log")))
      .toEqual(["error_log /var/log/nginx/error.log crit;"]);
    for (const line of lines.filter((l) => l.includes("error_log "))) {
      expect(line).toMatch(/^error_log \/var\/log\/nginx\/error\.log crit;$/);
    }
  });
});
