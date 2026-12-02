import { useState } from "react";
import { Disc3 } from "lucide-react";
import { cn } from "@/shared/utils/cn";

export type CoverArtSize = "sm" | "md" | "lg";

/** Pixel sizes: `sm` for track rows, `md` for release lists and the track page, `lg` for the release page (D18 P4). */
const SIZES: Record<CoverArtSize, { px: number; box: string; icon: string }> = {
  sm: { px: 40, box: "h-10 w-10", icon: "h-5 w-5" },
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
  className?: string;
  /** Rows load their images lazily; the release page's large cover loads at once. */
  loading?: "lazy" | "eager";
}

/**
 * A release's square cover (D18 CV6), or the `Disc3` placeholder on a muted square when there is none or the image
 * fails to load. Explicit width and height keep rows from shifting while images arrive.
 */
export function CoverArt({ url, size, releaseTitle, className, loading = "lazy" }: CoverArtProps) {
  const [failed, setFailed] = useState(false);
  const { px, box, icon } = SIZES[size];
  const alt = releaseTitle ? `Cover of ${releaseTitle}` : "";

  if (!url || failed) {
    return (
      <div
        // D24 DP12: a decorative-rule edge and a full-strength icon (measured: edge 1.95 light / 2.04 dark on the canvas,
        // icon 5.18 / 7.07 on the tile; the old borderless tile was 1.11 / 1.25 and its /60 icon 2.42 / 3.52).
        className={cn("flex shrink-0 items-center justify-center rounded-md border border-rule bg-muted text-muted-foreground", box, className)}
        {...(alt ? { role: "img", "aria-label": alt } : { "aria-hidden": true })}
        data-testid="cover-placeholder"
      >
        <Disc3 className={icon} />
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
      decoding="async"
      className={cn("shrink-0 rounded-md bg-muted object-cover", box, className)}
      onError={() => setFailed(true)}
    />
  );
}
