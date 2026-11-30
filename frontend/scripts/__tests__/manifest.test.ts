import { describe, it, expect } from "vitest";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { SITE_META_DESCRIPTION } from "@/shared/constants/legalEntity";

// The installed-app description is the site's meta description (UX9, 2026-11-28; it described the tattoo SaaS).
describe("manifest.json", () => {
  const manifest = JSON.parse(readFileSync(resolve(import.meta.dirname, "../../public/manifest.json"), "utf8")) as {
    description: string;
  };

  it("uses the site's meta description", () => {
    expect(manifest.description).toBe(SITE_META_DESCRIPTION);
  });

  it("says nothing about studios, bookings or appointments", () => {
    expect(JSON.stringify(manifest)).not.toMatch(/tattoo|studio|appointment|booking/i);
  });
});
