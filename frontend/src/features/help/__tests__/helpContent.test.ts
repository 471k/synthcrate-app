import { describe, it, expect } from "vitest";
import { HELP_ARTICLES, FAQ_ITEMS } from "../helpContent";
import { searchHelp } from "../helpSearch";
import userManualHtml from "../../../../public/user-manual/index.html?raw";

describe("helpContent", () => {
  it("has no duplicate article ids", () => {
    const ids = HELP_ARTICLES.map((a) => a.id);
    expect(new Set(ids).size).toBe(ids.length);
  });

  it("has no duplicate faq ids", () => {
    const ids = FAQ_ITEMS.map((f) => f.id);
    expect(new Set(ids).size).toBe(ids.length);
  });

  it("every relatedArticleId references a real article", () => {
    const articleIds = new Set(HELP_ARTICLES.map((a) => a.id));
    for (const article of HELP_ARTICLES) {
      for (const relatedId of article.relatedArticleIds ?? []) {
        expect(articleIds.has(relatedId)).toBe(true);
      }
    }
    for (const faq of FAQ_ITEMS) {
      for (const relatedId of faq.relatedArticleIds ?? []) {
        expect(articleIds.has(relatedId)).toBe(true);
      }
    }
  });

  it("every article has at least one role", () => {
    for (const article of HELP_ARTICLES) {
      expect(article.roles.length).toBeGreaterThan(0);
    }
  });

  it("every faq has at least one role", () => {
    for (const faq of FAQ_ITEMS) {
      expect(faq.roles.length).toBeGreaterThan(0);
    }
  });

  it("every article with a route starts with '/'", () => {
    for (const article of HELP_ARTICLES) {
      if (article.route) {
        expect(article.route.startsWith("/")).toBe(true);
      }
    }
  });

  it("has at least 18 FAQ items", () => {
    expect(FAQ_ITEMS.length).toBeGreaterThanOrEqual(18);
  });
});

// PD98, DB3 (D49): the classification article is named after the labels it explains, not "the AI label" (in a
// Beatport-style store "label" means the record label, PD91). Its id, and so the manual's anchor, did not change.
describe("the classification article (listener-ai-labels)", () => {
  const TITLE = "What “Fully AI” and “AI-assisted” mean";
  const article = HELP_ARTICLES.find((a) => a.id === "listener-ai-labels");

  it("is titled after the two labels and keeps its id", () => {
    expect(article?.title).toBe(TITLE);
    expect(HELP_ARTICLES.some((a) => /\bAI label\b/i.test(a.title))).toBe(false);
  });

  it("is found by the new words in its title, and still by the old name through a keyword", () => {
    for (const query of ["Fully AI", "AI-assisted"]) {
      expect(searchHelp(query, HELP_ARTICLES, FAQ_ITEMS), query).toContainEqual(
        expect.objectContaining({ type: "article", id: "listener-ai-labels", matchedOn: "title" }));
    }
    expect(searchHelp("AI label", HELP_ARTICLES, FAQ_ITEMS)).toContainEqual(
      expect.objectContaining({ type: "article", id: "listener-ai-labels", matchedOn: "keyword" }));
    expect(article?.keywords).toEqual(expect.arrayContaining(["fully ai", "ai-assisted", "ai label"]));
  });

  it("has the same title in the manual: the menu, the section heading and every Related link, on the same anchor", () => {
    expect(userManualHtml).not.toMatch(/What the AI label on a track means/);
    expect(userManualHtml).toContain(`<a href="#listener-ai-labels" data-nav-link>${TITLE}</a>`);
    expect(userManualHtml).toContain(`<section id="listener-ai-labels" data-role="everyone">\n<h2><span class="role-badge role-everyone">Everyone</span> ${TITLE}</h2>`);
    const links = [...userManualHtml.matchAll(/<a href="#listener-ai-labels" data-nav-link>([^<]+)<\/a>/g)].map((m) => m[1]);
    expect(links).toHaveLength(6); // the menu and five Related lines
    expect(new Set(links)).toEqual(new Set([TITLE]));
  });
});
