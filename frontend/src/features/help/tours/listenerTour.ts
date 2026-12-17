import type { TourStep } from "@/shared/components/OnboardingTour";

/** The listener tour (extraction P5, renamed from the template's client tour). The listener's menu is Discover
 * and their account; the template's bookings, studios, messages, waitlist, designs and saved-cards steps went
 * with the tattoo domain. */
export const listenerTourSteps: TourStep[] = [
  {
    targetSelector: '[data-tour="listener-discover-nav"]',
    title: "Discover",
    body: "Browse every track here. Filter by genre, the AI that made it, vocals, AI use or release date, and sort by newest, oldest or title.",
  },
  {
    // D53 (PD85): the catalog header's search (a box on a computer, a magnifying glass on a phone).
    targetSelector: '[data-tour="public-search"]',
    title: "Search",
    body: "Find a track or a release by its title, or a creator by name. On a phone, select the magnifying glass.",
  },
  {
    targetSelector: '[data-tour="listener-charts-nav"]',
    title: "Charts",
    body: "This week's Top 100, Hype and Staff picks, ranked by how many different listeners played each track. Your plays count toward charts while you're signed in.",
  },
  {
    // D60. On a list of tracks with a preview (the first one's play button); elsewhere the tour skips this step.
    targetSelector: '[data-tour="listener-play-button"]',
    title: "Play a preview",
    body: "Select play on a track's cover to hear 2 minutes from the middle. The player stays at the bottom of the screen while you browse.",
  },
  {
    // On a track page only; elsewhere the tour skips this step.
    targetSelector: '[data-tour="listener-report-button"]',
    title: "Report a problem",
    body: "If a track copies your work, impersonates someone or breaks the rules, report it here. Our team reviews every report.",
  },
  {
    // D58 (PD131). On a track page only; elsewhere the tour skips this step.
    targetSelector: '[data-tour="listener-provenance-lines"]',
    title: "How it was made",
    body: "Each line is one part of the track. Thin and straight is AI, heavy and hand-drawn is a person, a mix is AI-assisted, no line means that part isn't in the track.",
  },
  {
    // On a track page only; elsewhere the tour skips this step.
    targetSelector: '[data-tour="listener-ai-score"]',
    title: "AI detection",
    body: "How much of this track an automated detector found to be AI. It's an estimate and can be wrong.",
  },
  {
    targetSelector: '[data-tour="listener-help-button"]',
    title: "Need help?",
    body: "Open this any time for searchable guides and FAQ — or press Shift+? from anywhere.",
  },
];
