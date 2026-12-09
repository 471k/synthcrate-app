#!/usr/bin/env node
// D53 (L7, DX4): features and layouts colour with theme tokens (bg-primary, text-muted-foreground, border-rule, …),
// never with Tailwind's raw palette (bg-violet-600, text-amber-400, …). This guard fails on a raw palette class in
// src/features/** or src/layouts/** unless the file and class are in raw-palette-allowlist.json (uses that predate the
// rule, each with a reason). New uses fail; an allowlisted use that is gone is reported so the list can shrink.
// No package: Node's own fs and path. Run: node scripts/check-raw-palette.mjs (part of `pnpm lint`).
import { readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join, relative, sep } from "node:path";
import { fileURLToPath } from "node:url";

const PREFIXES = "bg|text|border|ring|fill|stroke|from|via|to|outline|divide|placeholder";
const PALETTE =
  "slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose";
const SHADES = "50|[1-9]00|950";

/** One raw palette class, with an optional /opacity, standing alone (not part of a longer token name). */
export const RAW_PALETTE = new RegExp(
  `(?<![\\w-])(?:${PREFIXES})-(?:${PALETTE})-(?:${SHADES})(?:/\\d{1,3})?(?![\\w-])`,
  "g",
);

const SCANNED_DIRS = ["src/features", "src/layouts"];
const EXTENSIONS = [".ts", ".tsx"];

/** Every raw palette class in a source text, with its 1-based line. */
export function findRawClasses(text) {
  const found = [];
  text.split(/\r?\n/).forEach((line, i) => {
    for (const match of line.matchAll(RAW_PALETTE)) found.push({ line: i + 1, cls: match[0] });
  });
  return found;
}

function walk(dir, out) {
  for (const name of readdirSync(dir)) {
    const full = join(dir, name);
    if (statSync(full).isDirectory()) {
      if (name === "__tests__" || name === "node_modules") continue;
      walk(full, out);
    } else if (EXTENSIONS.some((e) => name.endsWith(e)) && !/\.test\.tsx?$/.test(name)) {
      out.push(full);
    }
  }
  return out;
}

/**
 * Checks `root` (the frontend folder) against `allowlist` (entries `{ file, class, reason }`, file relative to root
 * with forward slashes). Returns the violations (not allowlisted) and the stale entries (allowlisted, no longer used).
 */
export function check(root, allowlist) {
  const allowed = new Set(allowlist.map((e) => `${e.file}::${e.class}`));
  const used = new Set();
  const violations = [];
  for (const dir of SCANNED_DIRS) {
    let files = [];
    try {
      files = walk(join(root, dir), []);
    } catch {
      continue;
    }
    for (const full of files) {
      const file = relative(root, full).split(sep).join("/");
      for (const { line, cls } of findRawClasses(readFileSync(full, "utf8"))) {
        const key = `${file}::${cls}`;
        if (allowed.has(key)) used.add(key);
        else violations.push({ file, line, cls });
      }
    }
  }
  const stale = allowlist.filter((e) => !used.has(`${e.file}::${e.class}`));
  return { violations, stale };
}

function main() {
  const root = join(dirname(fileURLToPath(import.meta.url)), "..");
  const allowlist = JSON.parse(readFileSync(join(root, "scripts", "raw-palette-allowlist.json"), "utf8")).entries;
  const { violations, stale } = check(root, allowlist);
  for (const e of stale) {
    process.stdout.write(`raw-palette: allowlisted but no longer used (remove it): ${e.file} ${e.class}\n`);
  }
  if (violations.length > 0) {
    for (const v of violations) {
      process.stderr.write(`${v.file}:${v.line}  ${v.cls}  raw palette class: use a theme token (frontend.md, "Accent")\n`);
    }
    process.stderr.write(`raw-palette: ${violations.length} raw palette class(es) outside the allowlist.\n`);
    process.exit(1);
  }
  process.stdout.write(`raw-palette ok: no new raw palette classes (${allowlist.length} allowlisted).\n`);
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) main();
