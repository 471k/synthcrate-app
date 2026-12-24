import { test, expect } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";

// D64 (PD174): the embed card (/embed/track/:slug, /embed/release/:slug) in the site's colours. The API renders it
// (`EmbedRenderer.Render`), and this suite has no API, so the styles are read out of the C# file and put on the same
// markup. What the renderer writes is `SeoTests`' job; this checks how it looks and that it passes axe.
const source = readFileSync(resolve(import.meta.dirname, "../../SynthCrate.Application/Seo/SeoRendering.cs"), "utf8");
const css = source.slice(source.indexOf('"<style>'), source.indexOf("</style>")).match(/"[^"]*/g)!
  .filter((part) => part.includes("{")).map((part) => part.replace(/^"(<style>)?/, "")).join("");
const COVER = "data:image/svg+xml," + encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" width="96" height="96"><rect width="96" height="96" fill="#3A2A5C"/></svg>');
const card = (cover: boolean) => `<!doctype html><html lang="en"><head><meta charset="UTF-8" /><title>Midnight Ferry</title><style>${css}</style></head><body><main>
${cover ? `<img src="${COVER}" alt="Cover of Midnight Ferry" width="96" height="96" />` : ""}<h1>Midnight Ferry</h1>
<p>Midnight Ferry by Maria Silva Hoxhaj, on SynthCrate. Made with AI: Suno.</p>
<a href="https://synthcrate.test/track/midnight-ferry" target="_blank" rel="noopener">Listen on SynthCrate</a></main></body></html>`;

for (const cover of [true, false]) {
  test(`the embed card ${cover ? "with" : "without"} a cover: the site's colours, a 44 px button, a visible focus, axe`, async ({ page }) => {
    await page.setViewportSize({ width: 320, height: 260 });
    await page.setContent(card(cover));
    const style = (selector: string, property: string) => page.locator(selector)
      .evaluate((el, name) => getComputedStyle(el).getPropertyValue(name), property);
    expect(await style("body", "background-color")).toBe("rgb(19, 19, 20)");
    expect(await style("h1", "color")).toBe("rgb(241, 241, 242)");
    expect(await style("p", "color")).toBe("rgb(169, 169, 173)");
    expect(await style("a", "background-color")).toBe("rgb(108, 255, 58)");
    expect(await style("a", "color")).toBe("rgb(14, 31, 7)");
    const link = page.getByRole("link", { name: "Listen on SynthCrate" });
    expect((await link.boundingBox())!.height).toBeGreaterThanOrEqual(44);
    await page.keyboard.press("Tab");
    await expect(link).toBeFocused();
    expect(await style("a", "outline-color")).toBe("rgb(241, 241, 242)");
    const { violations } = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(violations.map((v) => v.id)).toEqual([]);
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);
  });
}
