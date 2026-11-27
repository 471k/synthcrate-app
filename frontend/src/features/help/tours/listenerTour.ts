import type { TourStep } from "@/shared/components/OnboardingTour";

/** The listener tour (extraction P5, renamed from the template's client tour). The listener's menu is Discover
 * and their account; the template's bookings, studios, messages, waitlist, designs and saved-cards steps went
 * with the tattoo domain. */
export const listenerTourSteps: TourStep[] = [
  {
    targetSelector: '[data-tour="listener-discover-nav"]',
    title: "Discover",
    body: "Browse creators' work here, search it, and open a creator's page. Signed in, you can save pieces and leave reviews.",
  },
  {
    targetSelector: '[data-tour="listener-charts-nav"]',
    title: "Charts",
    body: "This week's Top 100, Hype and Staff picks, ranked by how many different listeners played each track. Your plays count toward charts while you're signed in.",
  },
  {
    targetSelector: '[data-tour="listener-help-button"]',
    title: "Need help?",
    body: "Open this any time for searchable guides and FAQ — or press Shift+? from anywhere.",
  },
];
