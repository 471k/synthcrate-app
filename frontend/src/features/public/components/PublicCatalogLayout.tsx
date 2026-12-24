import { PublicPageHeader } from "./PublicPageHeader";
import { SiteFooter } from "@/shared/components/SiteFooter";
import { cn } from "@/shared/utils/cn";

interface PublicCatalogLayoutProps {
  children: React.ReactNode;
  /** "narrow" = today's max-w-3xl reading width; "wide" = the home page's multi-column width. */
  width?: "narrow" | "wide";
  /** "compact" trims the top padding (D26 DP14: Discover, to fit more rows on a desktop screen). */
  density?: "default" | "compact";
  /**
   * D64: rings spreading from a record behind the first screen (`page-grooves`, decorative). The classes say where the
   * record is: the layer's `top`, and `--groove-x`.
   */
  grooves?: string;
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
 * and `/artist/*`. The palette is on `:root` (index.css, D63), not set by this layout; the ground is a little lighter at the
 * top (`page-ground`, D64).
 */
export function PublicCatalogLayout({ children, width = "narrow", density = "default", grooves }: PublicCatalogLayoutProps) {
  return (
    <div className="page-ground flex min-h-screen flex-col bg-background">
      <PublicPageHeader />
      <div className="relative flex flex-1 flex-col">
        {grooves && (
          <div aria-hidden="true" data-testid="page-grooves" className="pointer-events-none absolute inset-0 overflow-clip">
            <div className={cn("page-grooves absolute inset-x-0 h-[1300px]", grooves)} />
          </div>
        )}
        <main id="main-content" className={cn("relative", MAIN_CLASSES[width], DENSITY_CLASSES[density])}>{children}</main>
      </div>
      <SiteFooter />
    </div>
  );
}
