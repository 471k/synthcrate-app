import { describe, it, expect } from "vitest";
import { readFileSync, readdirSync } from "node:fs";
import { resolve } from "node:path";

// Placeholder brand assets (UX6, UX9 2026-11-28): the share image and app icons were TattooOS artwork and the favicon
// was Vite's logo. These pin the regenerated files' sizes and that the old marks are gone.
const PUBLIC_DIR = resolve(import.meta.dirname, "../../public");

/** Width and height from a PNG's IHDR chunk (bytes 16-23, big-endian). */
function pngSize(relative: string): { width: number; height: number } {
  const bytes = readFileSync(resolve(PUBLIC_DIR, relative));
  expect(bytes.subarray(1, 4).toString("ascii"), relative).toBe("PNG");
  return { width: bytes.readUInt32BE(16), height: bytes.readUInt32BE(20) };
}

describe("brand assets", () => {
  it("og-image.png is 1200x630 and under ~300 KB", () => {
    expect(pngSize("og-image.png")).toEqual({ width: 1200, height: 630 });
    expect(readFileSync(resolve(PUBLIC_DIR, "og-image.png")).length).toBeLessThan(300 * 1024);
  });

  it("the share image's script has today's palette, its fonts and no small text (D64)", () => {
    const script = readFileSync(resolve(import.meta.dirname, "../generate-og-image.mjs"), "utf8");
    expect(script).toContain("#131314");
    expect(script).not.toMatch(/#3b1d7a|#863bff|#a78bfa|Georgia/i);
    for (const file of ["bodoni-moda-700.woff2", "bricolage-grotesque-700.woff2", "dm-sans-500.woff2"]) expect(script).toContain(file);
    expect(script).toContain("did not load; refusing to write");
    const sizes = [...script.matchAll(/font: \d+ (\d+)px/g)].map((m) => Number(m[1]));
    expect(sizes).toHaveLength(3);
    expect(Math.min(...sizes)).toBeGreaterThanOrEqual(28);
  });

  it.each([192, 512])("icon-%i.png is %ix%i", (size) => {
    expect(pngSize(`icons/icon-${size}.png`)).toEqual({ width: size, height: size });
  });

  it("favicon.svg is the S monogram, not the old logo", () => {
    const svg = readFileSync(resolve(PUBLIC_DIR, "favicon.svg"), "utf8");
    expect(svg).toContain(">S<");
    expect(svg).not.toContain("<path");
  });

  it("names no other product in frontend/public's text files", () => {
    const textFiles = readdirSync(PUBLIC_DIR, { recursive: true, encoding: "utf8" })
      .filter((f) => /\.(svg|json|txt|html|js|webmanifest)$/.test(f) && !f.startsWith("fonts"));
    for (const file of textFiles) {
      expect(readFileSync(resolve(PUBLIC_DIR, file), "utf8"), file).not.toMatch(/tattooos/i);
    }
  });
});
