import type { TourStep } from "@/shared/components/OnboardingTour";

/** The creator tour (extraction P5, renamed from the template's artist tour). The template's artist tour also
 * covered Today, the schedule, availability, clients, messages, designs, the waitlist and earnings; those went
 * with the tattoo domain. */
export const creatorTourSteps: TourStep[] = [
  {
    targetSelector: '[data-tour="creator-profile-nav"]',
    title: "Your profile",
    body: "Your public profile lives here: your photo, header image, bio and linked social accounts.",
  },
  {
    targetSelector: '[data-tour="creator-tracks-nav"]',
    title: "Your tracks",
    body: "Create releases and tracks here. Give each release a cover with \"Upload cover\". Once your email is confirmed, choose \"Upload audio\" on a track's row to upload its audio (WAV, FLAC, AIFF or MP3, within your daily and size limits). Before it can be published, choose its genre on the track's page, declare how each part was made and accept the attestation. Once it is published, the track shows its plays and how many count toward charts. A release or track taken down by moderation can't be changed until an appeal is upheld.",
  },
  {
    // On a published track's page only; elsewhere the tour skips this step.
    targetSelector: '[data-tour="creator-public-page-link"]',
    title: "Your public page",
    body: "Each published track has its own public page and link. Search engines and link previews show the same title, description and AI provenance.",
  },
  {
    // On a track's page only; elsewhere the tour skips this step.
    targetSelector: '[data-tour="creator-ai-detection-panel"]',
    title: "AI detection",
    body: "Your track's scan result, which is also public. Think it's wrong? Ask for a review.",
  },
  {
    targetSelector: '[data-tour="creator-moderation-nav"]',
    title: "Moderation notices",
    body: "If our team hides, removes or warns about something of yours, the notice and our reasons are here, and you can appeal. Work that was taken down can't be changed until an appeal is upheld.",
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
