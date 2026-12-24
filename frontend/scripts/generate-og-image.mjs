/**
 * Generates frontend/public/og-image.png (1200x630), the default social-preview image referenced by
 * index.html and the per-route metadata (<site>/og-image.png).
 *
 * THIS IS A PLACEHOLDER brand asset: the wordmark, the tagline and a record in the Pressing palette (D64), nothing
 * more. Replace frontend/public/og-image.png with real artwork when marketing supplies it (keep it 1200x630 and
 * under ~300 KB). Run manually — not part of `pnpm build`:
 *
 *   node scripts/generate-og-image.mjs
 *
 * Uses the Chromium that @playwright/test already installs (no new dependency) and the self-hosted fonts in
 * public/fonts, embedded as data: URLs (Chromium refuses a file:// font from the about:blank page setContent
 * renders), so nothing is fetched from the network. The record is drawn with the same gradients as `record-disc` and
 * `flare` in src/index.css. No text is under 28 px: share images are shown small.
 */
import { chromium } from "@playwright/test";
import { fileURLToPath } from "node:url";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";

// The SITE_TAGLINE text after "SynthCrate — " (legalEntity.ts), sentence-cased (UX9, 2026-11-28; placeholder, UX8).
const TAGLINE = "Charts and new music made with AI";
const SUBLINE = "Weekly charts · New tracks · How every track was made";

const here = dirname(fileURLToPath(import.meta.url));
const font = (file) => `url("data:font/woff2;base64,${readFileSync(join(here, "..", "public", "fonts", file)).toString("base64")}") format("woff2")`;
const FONTS = [
  { family: "Bodoni Moda", weight: 700, file: "bodoni-moda-700.woff2" },
  { family: "Bricolage Grotesque", weight: 700, file: "bricolage-grotesque-700.woff2" },
  { family: "DM Sans", weight: 500, file: "dm-sans-500.woff2" },
];
const LIGHT = "rgb(108 255 58 / .14), rgb(108 255 58 / .95) 14%, rgb(108 255 58 / .14) 34%, rgb(108 255 58 / .62) 58%, rgb(108 255 58 / .14) 80%, rgb(108 255 58 / .14)";

const html = `<!doctype html>
<html><head><meta charset="utf-8" /><style>
  ${FONTS.map((f) => `@font-face { font-family: "${f.family}"; font-weight: ${f.weight}; src: ${font(f.file)}; }`).join("\n  ")}
  html, body { margin: 0; width: 1200px; height: 630px; overflow: hidden; }
  body { position: relative; background: #131314; color: #F1F1F2; }
  .grooves {
    position: absolute; inset: 0;
    background: repeating-radial-gradient(circle at 1010px 315px, rgb(255 255 255 / .06) 0 1px, transparent 1.5px 14px);
    mask-image: radial-gradient(circle at 1010px 315px, #000 240px, transparent 780px);
  }
  .disc { position: absolute; left: 750px; top: 55px; width: 520px; height: 520px; }
  .vinyl {
    position: absolute; inset: 0; border-radius: 50%;
    background:
      conic-gradient(from 20deg, transparent 0 6%, rgb(242 242 244 / .2) 11%, transparent 17% 48%, rgb(242 242 244 / .26) 57%, transparent 65% 100%),
      repeating-radial-gradient(circle, #0B0B0B 0 2px, #1F1F20 2.6px 4px);
    box-shadow: 0 0 0 2px #050505, inset 0 0 0 5px #111112;
  }
  .label { position: absolute; inset: 34%; border-radius: 50%; background: #6CFF3A; }
  .hole { position: absolute; inset: 48%; border-radius: 50%; background: #131314; }
  .light { position: absolute; border-radius: 50%; background: conic-gradient(${LIGHT}); }
  .on-label { inset: 25%; opacity: .8; mask-image: radial-gradient(closest-side, transparent 61%, #000 67%, transparent 100%); }
  .on-rim { inset: -7%; opacity: .75; mask-image: radial-gradient(closest-side, transparent 83%, #000 88.5%, transparent 100%); }
  .words { position: absolute; left: 80px; top: 0; width: 610px; height: 630px; display: flex; flex-direction: column; justify-content: center; }
  .brand { font: 700 104px/1 "Bodoni Moda"; }
  .tag { margin-top: 34px; font: 700 46px/1.15 "Bricolage Grotesque"; letter-spacing: -.02em; }
  .sub { margin-top: 26px; font: 500 28px/1.4 "DM Sans"; color: #A9A9AD; text-wrap: balance; }
</style></head><body>
  <div class="grooves"></div>
  <div class="disc">
    <div class="vinyl"></div><div class="label"></div><div class="hole"></div>
    <div class="light on-label"></div><div class="light on-rim"></div>
  </div>
  <div class="words">
    <div class="brand">SynthCrate</div>
    <div class="tag">${TAGLINE}</div>
    <div class="sub">${SUBLINE}</div>
  </div>
</body></html>`;

const out = join(here, "..", "public", "og-image.png");

const browser = await chromium.launch();
const page = await browser.newPage({ viewport: { width: 1200, height: 630 }, deviceScaleFactor: 1 });
await page.setContent(html);
await page.evaluate(() => document.fonts.ready);
for (const f of FONTS) {
  const loaded = await page.evaluate((name) => document.fonts.check(name), `${f.weight} 16px "${f.family}"`);
  if (!loaded) throw new Error(`${f.family} did not load; refusing to write a fallback-font image.`);
}
await page.screenshot({ path: out, type: "png", clip: { x: 0, y: 0, width: 1200, height: 630 } });
await browser.close();
console.log(`wrote ${out}`);
