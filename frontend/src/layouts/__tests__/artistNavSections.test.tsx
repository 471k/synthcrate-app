import { describe, it, expect } from "vitest";
import { flattenNavItems, withNavBadges } from "@/shared/utils/navSections";
import { buildArtistSections } from "@/layouts/artistNavSections";

const BASE = { noticesHref: "/creator/moderation", portfolioHref: "/artists/a1" } as const;

describe("buildArtistSections", () => {
  // Risk-areas P2 added My Tracks at the top of the menu; P5 replaced Conduct Reports with Moderation notices.
  it("lists the creator's tracks, profile, then moderation notices", () => {
    const items = flattenNavItems(buildArtistSections({ ...BASE }));
    expect(items.map((i) => i.label)).toEqual(["My Tracks", "My Portfolio", "Moderation notices"]);
    expect(items[0]?.href).toBe("/creator/tracks");
    expect(items[1]?.href).toBe("/artists/a1");
  });

  it("leaves out My Portfolio until the creator has a profile", () => {
    const items = flattenNavItems(buildArtistSections({ ...BASE, portfolioHref: null }));
    expect(items.map((i) => i.label)).not.toContain("My Portfolio");
  });

  it("adds Notifications only when asked, and tour ids only when asked", () => {
    const withAll = flattenNavItems(buildArtistSections({ ...BASE, notifications: true, tourIds: true }));
    expect(withAll.map((i) => i.label)).toContain("Notifications");
    expect(withAll.find((i) => i.label === "Moderation notices")?.tourId).toBe("creator-moderation-nav");

    const plain = flattenNavItems(buildArtistSections({ ...BASE }));
    expect(plain.find((i) => i.label === "Moderation notices")?.tourId).toBeUndefined();
  });

  it("carries a badge on Moderation notices", () => {
    const items = flattenNavItems(withNavBadges(buildArtistSections({ ...BASE }), { "Moderation notices": 2 }));
    expect(items.find((i) => i.label === "Moderation notices")?.badge).toBe(2);
  });
});
