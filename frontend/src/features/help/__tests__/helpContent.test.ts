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

// D51 (AS8): the Account page and the account actions for an account without a password (Google or Apple sign-up).
describe("account Help covers accounts without a password (D51)", () => {
  const article = (id: string) => HELP_ARTICLES.find((a) => a.id === id)!;
  const text = (id: string) => [article(id).summary, ...article(id).steps, ...(article(id).tips ?? [])].join(" ");

  it("has an article for the Account page, for every role, on /account", () => {
    expect(article("account-overview")).toBeDefined();
    expect(article("account-overview").route).toBe("/account");
    expect(article("account-overview").roles).toHaveLength(4);
    expect(text("account-overview")).toMatch(/How you sign in/);
    expect(text("account-overview")).toMatch(/Set a password/);
  });

  it.each(["account-delete", "account-change-email", "account-change-password"])("%s explains both confirmations", (id) => {
    expect(text(id)).toMatch(/Confirm with Google/);
    expect(text(id)).toMatch(/Email me a link instead/);
    expect(text(id)).toMatch(/30 minutes/);
  });

  it("no longer sends Google and Apple accounts to support to delete their account", () => {
    expect(text("account-delete")).not.toMatch(/You need a password to confirm/);
  });

  it("answers the Google deletion question in the FAQ", () => {
    const faq = FAQ_ITEMS.find((f) => f.question === "I signed up with Google: how do I delete my account?");
    expect(faq).toBeDefined();
    expect(faq!.answer).toMatch(/confirm it's you with Google or with a link we email you/);
    expect(faq!.relatedArticleIds).toContain("account-delete");
  });

  it("has the same sections in the manual, with the menu entry for the Account page", () => {
    expect(userManualHtml).toContain('<li><a href="#account-overview" data-nav-link>Your Account page</a></li>');
    expect(userManualHtml).toContain('<section id="account-overview" data-role="everyone">');
    for (const id of ["account-delete", "account-change-email", "account-change-password"]) {
      const start = userManualHtml.indexOf(`<section id="${id}" data-role="everyone">`);
      const section = userManualHtml.slice(start, userManualHtml.indexOf("</section>", start));
      expect(section, id).toContain("Confirm with Google");
      expect(section, id).toContain("Email me a link instead");
    }
    expect(userManualHtml).not.toContain("You need a password to confirm; contact support instead.");
  });

  // D53 (A1, A4): the notice after Set a password, and the lockout, in the app and in the manual.
  // D68 (SE10): signing in has a limit of its own now, so both are explained, each with what still works.
  it("says a password added is emailed about, and how long each of the two lockouts lasts", () => {
    expect((article("account-change-password").tips ?? []).join(" ")).toContain("We'll email you to say a password was added.");
    expect(userManualHtml).toContain("We&#39;ll email you to say a password was added.");
    const faq = FAQ_ITEMS.find((f) => f.id === "faq-too-many-attempts");
    expect(faq?.answer).toMatch(/^There are two limits\./);
    expect(faq?.answer).toContain("are locked for 15 minutes; signing in still works.");
    expect(faq?.answer).toContain("after 5 wrong passwords within 15 minutes from one place, or 20 within an hour in all");
    const signIn = "Signing in has a limit of its own: 5 wrong passwords within 15 minutes from one place, or 20 within an hour in all";
    expect((article("account-overview").tips ?? []).join(" ")).toContain(`for 15 minutes. Wait 15 minutes, then try again. ${signIn}`);
    expect(userManualHtml).toContain(`for 15 minutes. Wait 15 minutes, then try again. ${signIn}`);
  });

  // AC2 (D51 P5): the admin genre rule.
  it("tells admins a published track keeps a genre, in the app and in the manual", () => {
    const tips = (article("admin-genres").tips ?? []).join(" ");
    expect(tips).toContain("A published track always keeps a genre: you can change it, not remove it.");
    expect(userManualHtml).toContain("A published track always keeps a genre: you can change it, not remove it.");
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
