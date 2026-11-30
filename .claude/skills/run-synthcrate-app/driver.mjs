// Drives the running SynthCrate web app with Playwright (the copy in frontend/node_modules, with its Chromium).
// Usage, from the repo root, after start.sh:
//   node .claude/skills/run-synthcrate-app/driver.mjs smoke                 # home + charts, fails on console errors
//   node .claude/skills/run-synthcrate-app/driver.mjs shot /charts/hype     # one page -> screenshot
//   node .claude/skills/run-synthcrate-app/driver.mjs shot / --width 360    # mobile width
// Screenshots land in .claude/skills/run-synthcrate-app/.run/ (gitignored). Prints the page title, the first
// heading and any console errors for each page; exits 1 if any page had a console error or a non-2xx document.
import { createRequire } from "node:module";
import { mkdirSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const repo = resolve(here, "../../..");
const require = createRequire(join(repo, "frontend", "package.json"));
const { chromium } = require("@playwright/test");

const base = process.env.SYNTHCRATE_WEB_URL ?? `http://localhost:${process.env.WEB_PORT ?? 5099}`;
const outDir = join(here, ".run");
mkdirSync(outDir, { recursive: true });

const args = process.argv.slice(2);
const cmd = args[0] ?? "smoke";
const widthIdx = args.indexOf("--width");
const width = widthIdx >= 0 ? Number(args[widthIdx + 1]) : 1280;
// Git Bash rewrites a leading-slash argument into a Windows path ("/charts/hype" -> "C:/Program Files/Git/charts/hype").
// Accept "charts/hype" too, and undo that rewrite when it already happened.
function appPath(arg) {
  const mangled = /^[A-Za-z]:[\\/].*?[\\/]Git([\\/].*)?$/.exec(arg);
  const p = mangled ? (mangled[1] ?? "/").replace(/\\/g, "/") : arg;
  return p.startsWith("/") ? p : `/${p}`;
}
const paths = cmd === "shot" ? [appPath(args[1] ?? "/")] : ["/", "/charts/top-100"];

const browser = await chromium.launch();
const context = await browser.newContext({ viewport: { width, height: 900 } });
// Pre-accept the cookie banner, which otherwise covers the bottom of every page (and buttons at 360 px).
await context.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
let failed = false;
for (const path of paths) {
  const page = await context.newPage();
  const errors = [];
  page.on("console", (m) => { if (m.type() === "error") errors.push(m.text()); });
  page.on("pageerror", (e) => errors.push(String(e)));
  const response = await page.goto(base + path, { waitUntil: "networkidle" });
  await page.locator("main h1, h1").first().waitFor({ timeout: 10_000 }).catch(() => {});
  const file = join(outDir, `${path.replace(/[^a-z0-9]+/gi, "_").replace(/^_|_$/g, "") || "home"}-${width}.png`);
  await page.screenshot({ path: file, fullPage: true });
  const h1 = (await page.locator("h1").first().textContent().catch(() => null))?.trim() ?? "(no h1)";
  const status = response?.status() ?? 0;
  console.log(`${path}  HTTP ${status}  title="${await page.title()}"  h1="${h1}"  -> ${file}`);
  for (const e of errors) console.log(`  console error: ${e}`);
  if (errors.length > 0 || status < 200 || status >= 300) failed = true;
  await page.close();
}
await browser.close();
process.exit(failed ? 1 : 0);
