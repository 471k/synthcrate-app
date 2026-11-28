import { describe, it, expect } from "vitest";
import { creatorTourSteps } from "../tours/creatorTour";
import { buildArtistSections } from "@/layouts/artistNavSections";
import { flattenNavItems } from "@/shared/utils/navSections";

describe("creatorTourSteps", () => {
  it("opens on the creator's own profile", () => {
    expect(creatorTourSteps[0].targetSelector).toBe('[data-tour="creator-portfolio-nav"]');
  });

  it("targets a real nav item for every nav step", () => {
    const navTourIds = flattenNavItems(buildArtistSections({
      noticesHref: "/creator/moderation", portfolioHref: "/artists/a1", notifications: true, tourIds: true,
    })).map((i) => i.tourId).filter(Boolean);

    for (const step of creatorTourSteps.filter((s) => s.targetSelector.endsWith('-nav"]'))) {
      const id = /data-tour="([^"]+)"/.exec(step.targetSelector)?.[1];
      expect(navTourIds).toContain(id);
    }
  });
});
