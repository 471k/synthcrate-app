import { describe, it, expect } from "vitest";
import type { RouteObject } from "react-router-dom";
import { HELP_ARTICLES, FAQ_ITEMS } from "../helpContent";
import { routes } from "@/app/router";
// `?raw` returns the file's text without Node's fs (see src/shared/__tests__/manifest.test.ts).
import userManualHtml from "../../../../public/user-manual/index.html?raw";

// Help and the user manual describe only what exists (extraction P5). The template's Help documented a tattoo
// studio (booking, schedule, clients, designs, forms, deposits, payments, studios); those features were deleted,
// and a guide to any of them would send people looking for screens that are not there.
const helpText = JSON.stringify(HELP_ARTICLES) + JSON.stringify(FAQ_ITEMS);
const TATTOO_DOMAIN = [/tattoo/i, /\bstudios?\b/i, /\bbook(ing|ings)?\b/i, /appointment/i, /deposit/i, /\bclients?\b/i, /consent/i, /intake/i, /waitlist/i, /gift card/i];

function allPaths(list: readonly RouteObject[], prefix = ""): string[] {
  return list.flatMap((r) => {
    const here = r.path ? `${prefix.replace(/\/$/, "")}/${r.path.replace(/^\//, "")}` : prefix;
    return [...(r.path ? [here] : []), ...allPaths(r.children ?? [], here)];
  });
}

describe("Help describes only the shell that exists", () => {
  it.each(TATTOO_DOMAIN)("helpContent.ts has no match for %s", (pattern) => {
    expect(helpText).not.toMatch(pattern);
  });

  it.each(TATTOO_DOMAIN)("the user manual has no match for %s", (pattern) => {
    expect(userManualHtml).not.toMatch(pattern);
  });

  it("every article's page is a real route", () => {
    const paths = new Set(allPaths(routes));
    const missing = HELP_ARTICLES
      .filter((a) => a.route && !paths.has(a.route.split("?")[0]))
      .map((a) => `${a.id} -> ${a.route}`);
    expect(missing).toEqual([]);
  });

  it("the manual carries the same guides as Help, each anchored by the article's id", () => {
    const anchors = [...userManualHtml.matchAll(/<section id="([^"]+)"/g)].map((m) => m[1]).filter((id) => id !== "intro");
    expect([...anchors].sort()).toEqual(HELP_ARTICLES.map((a) => a.id).sort());
  });
});
