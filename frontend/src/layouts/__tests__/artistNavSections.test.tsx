import { describe, it, expect } from "vitest";
import { flattenNavItems, withNavBadges } from "@/shared/utils/navSections";
import { buildArtistSections } from "@/layouts/artistNavSections";

const BASE = { reportsHref: "/conduct-reports", portfolioHref: "/artists/a1" } as const;

describe("buildArtistSections", () => {
  // Risk-areas P2 added My Tracks (the creator's releases and tracks) at the top of the menu.
  it("lists the creator's tracks, profile, then conduct reports", () => {
    const items = flattenNavItems(buildArtistSections({ ...BASE }));
    expect(items.map((i) => i.label)).toEqual(["My Tracks", "My Portfolio", "Conduct Reports"]);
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
    expect(withAll.find((i) => i.label === "Conduct Reports")?.tourId).toBe("creator-conduct-reports-nav");

    const plain = flattenNavItems(buildArtistSections({ ...BASE }));
    expect(plain.find((i) => i.label === "Conduct Reports")?.tourId).toBeUndefined();
  });

  it("carries a badge on Conduct Reports", () => {
    const items = flattenNavItems(withNavBadges(buildArtistSections({ ...BASE }), { "Conduct Reports": 2 }));
    expect(items.find((i) => i.label === "Conduct Reports")?.badge).toBe(2);
  });
});
