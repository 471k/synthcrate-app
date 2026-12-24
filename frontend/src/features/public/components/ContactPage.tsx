import { PublicContentLayout } from "./PublicContentLayout";
import { ROUTE_META } from "@/shared/seo/siteRoutes";
import { contactEmail } from "@/shared/constants/contact";

// The template's contact form posted to a Contact endpoint that the extraction (2026-11-25) removed with
// the tattoo domain. Until a contact channel is decided (extraction prompt E4), the page shows the
// configured address, or says plainly that none is set.
export function ContactPage() {
  const email = contactEmail();

  return (
    <PublicContentLayout
      title={ROUTE_META["/contact"].title}
      description={ROUTE_META["/contact"].description}
      canonicalPath="/contact"
    >
      <h1 className="font-display text-2xl font-bold tracking-tight">Contact</h1>
      {email ? (
        <p className="mt-3 text-sm text-muted-foreground">
          Questions, support, or privacy requests (including data access or erasure)? Email us at{" "}
          <a href={`mailto:${email}`} className="underline underline-offset-2 hover:text-foreground">
            {email}
          </a>
          .
        </p>
      ) : (
        <p className="mt-3 text-sm text-muted-foreground">A contact address has not been set up yet.</p>
      )}
    </PublicContentLayout>
  );
}
