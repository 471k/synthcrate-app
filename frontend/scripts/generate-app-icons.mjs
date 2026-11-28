/**
 * Generates frontend/public/icons/icon-192.png and icon-512.png, the installed-app icons named in
 * public/manifest.json.
 *
 * THIS IS A PLACEHOLDER brand asset (UX6, UX9 2026-11-28): a Bodoni Moda "S" monogram in the After Hours primary
 * (#863BFF) on the After Hours dark canvas (#19161D), the same mark the header shows below 400px. Replace both PNGs
 * with real artwork when design supplies a logo (keep the sizes). Run manually — not part of `pnpm build`:
 *
 *   node scripts/generate-app-icons.mjs
 *
 * Uses the Chromium that @playwright/test already installs (no new dependency) and the self-hosted font in
 * public/fonts, embedded as a data: URL (Chromium refuses a file:// font from the about:blank page setContent
 * renders), so nothing is fetched from the network.
 */
import { chromium } from "@playwright/test";
import { fileURLToPath } from "node:url";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";

const CANVAS = "#19161D";
const PRIMARY = "#863BFF";
const SIZES = [192, 512];

const here = dirname(fileURLToPath(import.meta.url));
const fontUrl = `data:font/woff2;base64,${readFileSync(join(here, "..", "public", "fonts", "bodoni-moda-700.woff2")).toString("base64")}`;

function html(size) {
  return `<!doctype html>
<html><head><meta charset="utf-8" /><style>
  @font-face { font-family: "Bodoni Moda"; font-weight: 700; src: url("${fontUrl}") format("woff2"); }
  html, body { margin: 0; width: ${size}px; height: ${size}px; }
  body {
    display: flex; align-items: center; justify-content: center; background: ${CANVAS};
    color: ${PRIMARY}; font-family: "Bodoni Moda", Didot, Georgia, serif; font-weight: 700;
    font-size: ${Math.round(size * 0.72)}px; line-height: 1;
  }
  span { transform: translateY(-${Math.round(size * 0.02)}px); }
</style></head><body><span>S</span></body></html>`;
}

const browser = await chromium.launch();
for (const size of SIZES) {
  const page = await browser.newPage({ viewport: { width: size, height: size }, deviceScaleFactor: 1 });
  await page.setContent(html(size));
  await page.evaluate(() => document.fonts.ready);
  const loaded = await page.evaluate(() => document.fonts.check('700 16px "Bodoni Moda"'));
  if (!loaded) throw new Error("Bodoni Moda did not load; refusing to write a fallback-font icon.");
  const out = join(here, "..", "public", "icons", `icon-${size}.png`);
  await page.screenshot({ path: out, type: "png", clip: { x: 0, y: 0, width: size, height: size } });
  await page.close();
  console.log(`wrote ${out}`);
}
await browser.close();
