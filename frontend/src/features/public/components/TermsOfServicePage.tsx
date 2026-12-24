import { PublicContentLayout } from "./PublicContentLayout";
import { LawyerReviewBanner } from "./LawyerReviewBanner";
import { legalOperatorText } from "@/shared/constants/legalEntity";
import { ROUTE_META } from "@/shared/seo/siteRoutes";

function Section({ heading, children }: { heading: string; children: React.ReactNode }) {
  return (
    <section className="mt-6">
      <h2 className="font-display text-lg font-bold tracking-tight">{heading}</h2>
      <p className="mt-2 text-sm text-muted-foreground">{children}</p>
    </section>
  );
}

// Structural outline only — binding text pending lawyer review (open question §3.4).
// UX9 (2026-11-28): the tattoo product's description and its "Bookings, deposits and payments" section were removed,
// never rewritten, and the rest renumbered (the removed text is in run-report-tattoo-remnant-removal-2026-11-28.md).
export function TermsOfServicePage() {
  return (
    <PublicContentLayout
      title={ROUTE_META["/terms"].title}
      description={ROUTE_META["/terms"].description}
      canonicalPath="/terms"
    >
      <h1 className="font-display text-2xl font-bold tracking-tight">Terms of Service</h1>
      <p className="mt-2 text-sm text-muted-foreground">
        These terms govern use of the SynthCrate platform, operated by {legalOperatorText()}.
      </p>

      <div className="mt-6">
        <LawyerReviewBanner />
      </div>

      <Section heading="1. The service">
        [Pending legal review: a description of the SynthCrate music catalog service.]
      </Section>
      <Section heading="2. Accounts and eligibility">
        You are responsible for the accuracy of your account information and for
        safeguarding your credentials.
      </Section>
      <Section heading="3. Acceptable use">
        You may not misuse the service, attempt to access other tenants&apos; data, or use
        it for unlawful purposes.
      </Section>
      <Section heading="4. Liability and changes">
        Liability limitations and the process for changes to these terms will be set out
        in the final reviewed text.
      </Section>
    </PublicContentLayout>
  );
}
