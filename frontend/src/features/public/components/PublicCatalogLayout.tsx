import { PublicPageHeader } from "./PublicPageHeader";
import { SiteFooter } from "@/shared/components/SiteFooter";

interface PublicCatalogLayoutProps {
  children: React.ReactNode;
  /** "narrow" = today's max-w-3xl reading width; "wide" = the home page's multi-column width. */
  width?: "narrow" | "wide";
}

const MAIN_CLASSES: Record<NonNullable<PublicCatalogLayoutProps["width"]>, string> = {
  narrow: "mx-auto w-full max-w-3xl flex-1 space-y-4 px-4 py-10",
  wide: "mx-auto w-full max-w-6xl flex-1 space-y-10 px-4 py-10",
};

/**
 * The shared shell of the public catalog (UX1): `/` signed out, `/charts/*`, `/genre/*`, `/track/*`, `/release/*`
 * and `/artist/*`. The After Hours palette comes from the one app-wide scope in `main.tsx` (`AppThemeScope`, UX7),
 * not from this layout.
 */
export function PublicCatalogLayout({ children, width = "narrow" }: PublicCatalogLayoutProps) {
  return (
    <div className="flex min-h-screen flex-col bg-background">
      <PublicPageHeader />
      <main id="main-content" className={MAIN_CLASSES[width]}>{children}</main>
      <SiteFooter />
    </div>
  );
}
