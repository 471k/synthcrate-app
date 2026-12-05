// PW3 (D43): fails the build when the entry chunk (the script index.html loads first, gzipped) grows past its budget.
// Every visitor downloads it before any page renders; page code belongs in the route chunks (PW1).
//
// Budget = the entry chunk measured after route splitting, plus 10 %, rounded up to 5 KB (1 KB = 1024 bytes):
// measured 2026-12-05 on feat/route-splitting-2026-12-05: 980,314 bytes raw, 301,278 bytes gzip (Node's default
// level) = 294.2 KB → 294.2 × 1.1 = 323.6 → 325 KB. Raise it on purpose, with the new measurement and the reason,
// never to make a red build pass. Run after `pnpm build`: `pnpm check:bundle` (optional arguments, for the test:
// a dist folder and a budget in KB).
import { readFileSync } from "node:fs";
import { gzipSync } from "node:zlib";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";

export const ENTRY_GZIP_BUDGET_KB = 325;

/** The entry chunk's path inside dist, from index.html's module script. */
export function entryChunkPath(indexHtml) {
  const match = indexHtml.match(/<script\b[^>]*\btype="module"[^>]*\bsrc="\/(assets\/[^"]+\.js)"/);
  if (!match) throw new Error("check-bundle-size: no module script in dist/index.html");
  return match[1];
}

/** Gzipped size of the entry chunk, and whether it is within the budget. */
export function checkEntryChunk(distDir, budgetKb = ENTRY_GZIP_BUDGET_KB) {
  const entry = entryChunkPath(readFileSync(resolve(distDir, "index.html"), "utf8"));
  const bytes = readFileSync(resolve(distDir, entry));
  const gzip = gzipSync(bytes).length;
  return { entry, raw: bytes.length, gzip, budget: budgetKb * 1024, ok: gzip <= budgetKb * 1024 };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const distDir = process.argv[2] ? resolve(process.argv[2]) : resolve(fileURLToPath(new URL("..", import.meta.url)), "dist");
  const budgetKb = process.argv[3] ? Number(process.argv[3]) : ENTRY_GZIP_BUDGET_KB;
  const r = checkEntryChunk(distDir, budgetKb);
  const kb = (n) => (n / 1024).toFixed(1);
  const line = `entry chunk ${r.entry}: ${kb(r.gzip)} KB gzip (${kb(r.raw)} KB raw), budget ${kb(r.budget)} KB`;
  if (r.ok) {
    process.stdout.write(`check:bundle ok: ${line}\n`);
  } else {
    process.stderr.write(`check:bundle FAILED: ${line}. Load the new code with a route (PW1) or raise the budget on purpose.\n`);
    process.exit(1);
  }
}
