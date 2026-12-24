import type { ReactNode } from "react";
import { CoverArt } from "@/shared/components/CoverArt";

/**
 * A record in a crate (D64): a square cover with the top of its disc showing behind it. Decorative: the title beside it
 * names the track or the release. `children` sits on the cover (a play button).
 */
export function CrateSleeve({ coverUrl, placeholderKey, children }: {
  coverUrl: string | null | undefined;
  placeholderKey: string;
  children?: ReactNode;
}) {
  return (
    <div className="relative pt-8">
      <div aria-hidden="true" className="record-disc pointer-events-none absolute inset-x-[7%] top-0 aspect-square" />
      <div className="relative">
        <CoverArt url={coverUrl} size="lg" placeholderKey={placeholderKey} className="max-w-none" />
        {children}
      </div>
    </div>
  );
}
