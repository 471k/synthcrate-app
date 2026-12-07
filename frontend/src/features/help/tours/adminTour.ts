import type { TourStep } from "@/shared/components/OnboardingTour";
import { FEATURES } from "@/shared/config/features";

/** The admin tour. Each step points at an entry the admin menu renders; the template's studios step went with
 * the studios, and the subscriptions step shows only while the Billing module is on (P4). */
export const adminTourSteps: TourStep[] = [
  {
    targetSelector: '[data-tour="admin-dashboard-nav"]',
    title: "Platform overview",
    body: "Your starting point, with every back-office tool one click away.",
  },
  {
    targetSelector: '[data-tour="admin-traffic-nav"]',
    title: "Live traffic",
    body: "See who's on the site right now — guests and signed-in users by role, where they're browsing from, and trends over time.",
  },
  {
    targetSelector: '[data-tour="admin-audit-log-nav"]',
    title: "Audit log",
    body: "Every recorded admin and account action, in one searchable log.",
  },
  {
    targetSelector: '[data-tour="admin-plans-nav"]',
    title: "Plans",
    body: "The plans on offer and their limits.",
  },
  ...(FEATURES.billing
    ? [{
        targetSelector: '[data-tour="admin-subscriptions-nav"]',
        title: "Subscription oversight",
        body: "Review every subscription's status and take action.",
      }]
    : []),
  {
    targetSelector: '[data-tour="admin-moderation-nav"]',
    title: "Moderation",
    body: "Reports about tracks, releases and creators, your decisions and their statements of reasons, creators' appeals, system flags and protected names.",
  },
  {
    targetSelector: '[data-tour="admin-recently-deleted-nav"]',
    title: "Recently deleted",
    body: "Tracks and releases creators deleted in the last 30 days. Restore one here if it was deleted by mistake.",
  },
  {
    targetSelector: '[data-tour="admin-ai-provenance-nav"]',
    title: "AI provenance",
    body: "The AI generator list creators choose from, and the attestation wording they accept before publishing.",
  },
  {
    targetSelector: '[data-tour="admin-genres-nav"]',
    title: "Genres",
    body: "The genres and sub-genres creators choose from. Add, rename or deactivate them here; a track keeps a genre that is no longer offered.",
  },
  {
    targetSelector: '[data-tour="admin-ai-detection-nav"]',
    title: "AI detection",
    body: "Scan results for every track, quota and backlog, and controls to rescan or hide a disputed public score.",
  },
  {
    targetSelector: '[data-tour="admin-charts-nav"]',
    title: "Charts",
    body: "Curate the Staff picks chart, and look up exactly why a track's plays were excluded when a creator asks.",
  },
  {
    targetSelector: '[data-tour="admin-audio-cost-nav"]',
    title: "Audio cost",
    body: "What audio is stored now, and monthly cost estimates for any scenario from the storage rate card. Estimates only; nothing is ever paused.",
  },
  {
    targetSelector: '[data-tour="admin-help-button"]',
    title: "Need help?",
    body: "Open this any time for searchable guides and FAQ — or press Shift+? from anywhere.",
  },
];
