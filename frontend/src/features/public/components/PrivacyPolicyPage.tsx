import { Link } from "react-router-dom";
import { PublicContentLayout } from "./PublicContentLayout";
import { LawyerReviewBanner } from "./LawyerReviewBanner";
import { legalOperatorText } from "@/shared/constants/legalEntity";
import { ROUTE_META } from "@/shared/seo/siteRoutes";

function Section({ heading, children }: { heading: string; children: React.ReactNode }) {
  return (
    <section className="mt-6">
      <h2 className="font-display text-lg font-bold tracking-tight">{heading}</h2>
      <div className="mt-2 space-y-2 text-sm text-muted-foreground">{children}</div>
    </section>
  );
}

// Structural outline only — binding text pending lawyer review (open question §3.4).
// Content bar set by GDPR Art. 13/14 and Albania's Law 124/2024 on Personal Data
// Protection. Truthful to what the app actually does; not marketing copy.
// UX9 (2026-11-28): every statement about the tattoo product's data was removed, never rewritten; sections left
// empty say "[Pending legal review.]" (the removed text is in run-report-tattoo-remnant-removal-2026-11-28.md).
export function PrivacyPolicyPage() {
  return (
    <PublicContentLayout
      title={ROUTE_META["/privacy"].title}
      description={ROUTE_META["/privacy"].description}
      canonicalPath="/privacy"
    >
      <h1 className="font-display text-2xl font-bold tracking-tight">Privacy Policy</h1>
      <p className="mt-2 text-sm text-muted-foreground">
        SynthCrate is operated by {legalOperatorText()}, the data controller for the personal data
        described below.
      </p>

      <div className="mt-6">
        <LawyerReviewBanner />
      </div>

      <Section heading="1. Personal data we collect">
        <p>[Pending legal review.]</p>
      </Section>

      <Section heading="2. Purposes and legal basis">
        <p>[Pending legal review.]</p>
      </Section>

      <Section heading="3. Data retention">
        <p>
          We keep records only as long as necessary for the purposes above and applicable
          law.
        </p>
      </Section>

      <Section heading="4. Sub-processors">
        <ul className="list-disc space-y-1 pl-5">
          <li>Cloudflare R2 — file/image storage and CDN</li>
          <li>Resend — transactional email (including relaying contact-form messages)</li>
          <li>Our hosting provider — application and database hosting</li>
        </ul>
        <p>
          <strong>Contact form.</strong> When you use our contact form, your name, email, and
          message are relayed to our support inbox by email (via Resend) so we can reply. Contact
          submissions are <strong>not stored in our database</strong> beyond that email delivery.
        </p>
      </Section>

      <Section heading="5. Your rights">
        <p>
          Under Law 124/2024 and the GDPR you have the right to access, rectify, erase,
          restrict, port, and object to processing of your personal data, and to withdraw
          consent at any time — withdrawal is as easy to exercise as giving consent. To
          request erasure of your data, contact us via the{" "}
          <Link to="/contact" className="underline underline-offset-2 hover:text-foreground">
            Contact
          </Link>{" "}
          page.
        </p>
      </Section>

      <Section heading="6. Controller and contact">
        <p>
          Data controller: {legalOperatorText()}. For any privacy request or to reach our
          data-protection contact, see the{" "}
          <Link to="/contact" className="underline underline-offset-2 hover:text-foreground">
            Contact
          </Link>{" "}
          page.
        </p>
      </Section>
    </PublicContentLayout>
  );
}
