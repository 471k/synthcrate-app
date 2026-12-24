import { useState } from "react";
import { Disc3 } from "lucide-react";
import { cn } from "@/shared/utils/cn";
import { coverGradientClass } from "@/shared/utils/coverPlaceholder";

export type CoverArtSize = "sm" | "row" | "md" | "lg";

/**
 * Pixel sizes (D18 P4): `sm` for track rows, `row` for a row on a plate (D64), `md` for lists of releases, `lg` as wide as
 * its box, for a record's sleeve and the crates.
 */
const SIZES: Record<CoverArtSize, { px: number; box: string; icon: string }> = {
  sm: { px: 40, box: "h-10 w-10", icon: "h-5 w-5" },
  row: { px: 48, box: "h-12 w-12", icon: "h-6 w-6" },
  md: { px: 96, box: "h-24 w-24", icon: "h-8 w-8" },
  lg: { px: 320, box: "aspect-square w-full max-w-80", icon: "h-16 w-16" },
};

interface CoverArtProps {
  /** The release cover's public URL, or null when the release has none. */
  url: string | null | undefined;
  size: CoverArtSize;
  /**
   * The release title for the image's alt text ("Cover of …"). Leave it out when the title is already in the same row
   * and the image is decorative: the image then gets `alt=""`.
   */
  releaseTitle?: string;
  /**
   * D53 (L6): what picks the placeholder's gradient, so one release always looks the same: the release's slug where the
   * page knows its release, else the track's id (a catalog row carries no release).
   */
  placeholderKey?: string | null;
  className?: string;
  /** Rows load their images lazily; the release page's large cover loads at once. */
  loading?: "lazy" | "eager";
  /** D64: the one cover on the first screen, which the browser should fetch before the rest. */
  priority?: boolean;
}

/**
 * A release's square cover (D18 CV6), or a generated placeholder when there is none or the image fails to load: one of
 * eight two-colour gradients picked by `placeholderKey` (D53, L6), with the `Disc3` icon at reduced opacity. Explicit
 * width and height keep rows from shifting while images arrive; the placeholder has the same box.
 */
export function CoverArt({ url, size, releaseTitle, placeholderKey, className, loading = "lazy", priority = false }: CoverArtProps) {
  const [failed, setFailed] = useState(false);
  const { px, box, icon } = SIZES[size];
  const alt = releaseTitle ? `Cover of ${releaseTitle}` : "";

  if (!url || failed) {
    return (
      <div
        // D24 DP12 kept the decorative-rule edge. D53 (L6): a two-colour gradient from the theme's eight cover pairs
        // (bg-muted underneath, for a browser without gradients), and the icon at reduced opacity: the tile is decorative,
        // its name (when it has one) is the aria-label.
        className={cn(
          "flex shrink-0 items-center justify-center rounded-md border border-rule bg-muted bg-linear-to-br text-foreground",
          coverGradientClass(placeholderKey),
          box,
          className,
        )}
        {...(alt ? { role: "img", "aria-label": alt } : { "aria-hidden": true })}
        data-testid="cover-placeholder"
      >
        <Disc3 className={cn(icon, "opacity-40")} aria-hidden="true" />
      </div>
    );
  }

  return (
    <img
      src={url}
      alt={alt}
      width={px}
      height={px}
      loading={loading}
      fetchPriority={priority ? "high" : undefined}
      decoding="async"
      className={cn("shrink-0 rounded-md bg-muted object-cover", box, className)}
      onError={() => setFailed(true)}
    />
  );
}
