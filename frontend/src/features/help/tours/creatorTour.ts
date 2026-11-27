import type { TourStep } from "@/shared/components/OnboardingTour";

/** The creator tour (extraction P5, renamed from the template's artist tour). The template's artist tour also
 * covered Today, the schedule, availability, clients, messages, designs, the waitlist and earnings; those went
 * with the tattoo domain. */
export const creatorTourSteps: TourStep[] = [
  {
    targetSelector: '[data-tour="creator-portfolio-nav"]',
    title: "Your profile",
    body: "Your public profile, your portfolio and your linked social accounts live here.",
  },
  {
    targetSelector: '[data-tour="creator-tracks-nav"]',
    title: "Your tracks",
    body: "Create releases and tracks here, then open a track to upload its audio (WAV, FLAC, AIFF or MP3, within your daily and size limits). Before it can be published, declare how it was made and accept the attestation. Once it is published, the track shows its plays and how many count toward charts.",
  },
  {
    targetSelector: '[data-tour="creator-conduct-reports-nav"]',
    title: "Reports about you",
    body: "If someone files a conduct report about you, you can read it here — their identity is never shown to you.",
  },
  {
    targetSelector: '[data-tour="creator-notifications-bell"]',
    title: "Notifications",
    body: "Updates for you show up here.",
  },
  {
    targetSelector: '[data-tour="creator-help-button"]',
    title: "Need help?",
    body: "Open this any time for searchable guides and FAQ — or press Shift+? from anywhere.",
  },
];
