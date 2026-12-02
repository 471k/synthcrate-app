import { PublicPageHeader } from "./PublicPageHeader";
import { SiteFooter } from "@/shared/components/SiteFooter";
import { cn } from "@/shared/utils/cn";

interface PublicCatalogLayoutProps {
  children: React.ReactNode;
  /** "narrow" = today's max-w-3xl reading width; "wide" = the home page's multi-column width. */
  width?: "narrow" | "wide";
  /** "compact" trims the top padding (D26 DP14: Discover, to fit more rows on a desktop screen). */
  density?: "default" | "compact";
}

const MAIN_CLASSES: Record<NonNullable<PublicCatalogLayoutProps["width"]>, string> = {
  narrow: "mx-auto w-full max-w-3xl flex-1 space-y-4 px-4",
  wide: "mx-auto w-full max-w-6xl flex-1 space-y-10 px-4",
};
const DENSITY_CLASSES: Record<NonNullable<PublicCatalogLayoutProps["density"]>, string> = {
  default: "py-10",
  compact: "pt-6 pb-10",
};

/**
 * The shared shell of the public catalog (UX1): `/` signed out, `/charts/*`, `/genre/*`, `/track/*`, `/release/*`
 * and `/artist/*`. The After Hours palette comes from the one app-wide scope in `main.tsx` (`AppThemeScope`, UX7),
 * not from this layout.
 */
export function PublicCatalogLayout({ children, width = "narrow", density = "default" }: PublicCatalogLayoutProps) {
  return (
    <div className="flex min-h-screen flex-col bg-background">
      <PublicPageHeader />
      <main id="main-content" className={cn(MAIN_CLASSES[width], DENSITY_CLASSES[density])}>{children}</main>
      <SiteFooter />
    </div>
  );
}
