import { describe, it, expect, afterAll } from "vitest";
import { execFileSync } from "node:child_process";
import { mkdtempSync, mkdirSync, writeFileSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { randomBytes } from "node:crypto";

// PW3 (D43): the entry-chunk budget fails the build when the script index.html loads first grows past it.
const script = resolve(import.meta.dirname, "../check-bundle-size.mjs");
const dist = mkdtempSync(join(tmpdir(), "bundle-budget-"));
mkdirSync(join(dist, "assets"));
writeFileSync(join(dist, "index.html"), '<!doctype html><script type="module" crossorigin src="/assets/index-abc.js"></script>');
// Random bytes don't compress, so the gzip size is about the raw size: 40 KB.
writeFileSync(join(dist, "assets", "index-abc.js"), randomBytes(40 * 1024));
writeFileSync(join(dist, "assets", "PageChunk-def.js"), randomBytes(400 * 1024));
afterAll(() => rmSync(dist, { recursive: true, force: true }));

function run(budgetKb: number): { code: number; out: string } {
  try {
    return { code: 0, out: execFileSync(process.execPath, [script, dist, String(budgetKb)], { encoding: "utf8", stdio: "pipe" }) };
  } catch (e) {
    const err = e as { status: number; stderr: string };
    return { code: err.status, out: err.stderr };
  }
}

describe("check-bundle-size (PW3)", () => {
  it("passes when the entry chunk is within the budget, and ignores page chunks", () => {
    const r = run(45);
    expect(r.code).toBe(0);
    expect(r.out).toContain("assets/index-abc.js");
  });

  it("fails above the budget, naming the chunk", () => {
    const r = run(35);
    expect(r.code).toBe(1);
    expect(r.out).toMatch(/check:bundle FAILED: entry chunk assets\/index-abc\.js/);
  });

  it("keeps the measured budget in the script and runs it in CI right after the build", () => {
    expect(readFileSync(script, "utf8")).toMatch(/export const ENTRY_GZIP_BUDGET_KB = 325;/);
    const ci = readFileSync(resolve(import.meta.dirname, "../../../.github/workflows/ci.yml"), "utf8");
    const build = ci.indexOf("run: pnpm build");
    const check = ci.indexOf("run: pnpm check:bundle");
    expect(build).toBeGreaterThan(-1);
    expect(check).toBeGreaterThan(build);
    expect(ci.slice(build, check)).not.toMatch(/- name: (?!Entry chunk)/);
  });
});
