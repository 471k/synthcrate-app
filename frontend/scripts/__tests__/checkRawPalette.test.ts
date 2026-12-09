import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { readFileSync } from "node:fs";
import { afterEach, describe, expect, it } from "vitest";
// @ts-expect-error -- a plain Node script (no types); the test checks its behaviour.
import { check, findRawClasses } from "../check-raw-palette.mjs";

interface Entry { file: string; class: string; reason: string }

const roots: string[] = [];
function project(files: Record<string, string>): string {
  const root = mkdtempSync(join(tmpdir(), "raw-palette-"));
  roots.push(root);
  for (const [path, text] of Object.entries(files)) {
    mkdirSync(join(root, path, ".."), { recursive: true });
    writeFileSync(join(root, path), text);
  }
  return root;
}
afterEach(() => { for (const r of roots.splice(0)) rmSync(r, { recursive: true, force: true }); });

describe("check-raw-palette (D53, L7)", () => {
  it("finds raw palette classes, with an opacity, and not theme tokens or longer names", () => {
    const found = findRawClasses('cn("bg-violet-600 text-amber-400/80", "bg-primary text-muted-foreground border-rule")\nhover:bg-rose-50 from-cover-1-from');
    expect(found.map((f: { cls: string }) => f.cls)).toEqual(["bg-violet-600", "text-amber-400/80", "bg-rose-50"]);
    expect(found.map((f: { line: number }) => f.line)).toEqual([1, 1, 2]);
  });

  it("fails on a raw class in features or layouts that is not allowlisted, and passes it once listed", () => {
    const root = project({
      "src/features/a/A.tsx": 'export const A = () => <p className="text-red-600">x</p>;',
      "src/layouts/L.tsx": 'export const L = () => <p className="bg-primary">x</p>;',
    });
    expect(check(root, []).violations).toEqual([{ file: "src/features/a/A.tsx", line: 1, cls: "text-red-600" }]);
    const listed: Entry[] = [{ file: "src/features/a/A.tsx", class: "text-red-600", reason: "test" }];
    expect(check(root, listed)).toEqual({ violations: [], stale: [] });
  });

  it("ignores tests and folders outside features and layouts", () => {
    const root = project({
      "src/features/a/__tests__/A.test.tsx": '"text-red-600"',
      "src/features/a/B.test.ts": '"text-red-600"',
      "src/shared/components/C.tsx": '"text-red-600"',
    });
    expect(check(root, []).violations).toEqual([]);
  });

  it("reports an allowlisted class that is no longer used", () => {
    const root = project({ "src/features/a/A.tsx": '"bg-primary"' });
    const stale: Entry[] = [{ file: "src/features/a/A.tsx", class: "text-red-600", reason: "test" }];
    expect(check(root, stale).stale).toEqual(stale);
  });

  it("passes on the real source with the real allowlist, and the allowlist has no stale entries", () => {
    const root = resolve(import.meta.dirname, "../..");
    const allowlist = JSON.parse(readFileSync(join(root, "scripts", "raw-palette-allowlist.json"), "utf8")).entries as Entry[];
    expect(check(root, allowlist)).toEqual({ violations: [], stale: [] });
    expect(allowlist.every((e) => e.reason.length > 0)).toBe(true);
  });
});
