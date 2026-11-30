import type { ReactNode } from "react";

/**
 * The one After Hours scope for every SPA page (UX7, 2026-11-28), rendered in `main.tsx` around the router, the
 * toaster and the banners. It is a real box that paints the canvas (`bg-background`, `min-h-screen`), not
 * `display: contents`: `<body>` resolves `--color-background` unscoped, so a page whose own root has no background
 * would otherwise show the unscoped white or near-black behind it. Layouts must not set `data-theme` themselves.
 * Embeds and the crawler shell are API-rendered and stay neutral.
 */
export function AppThemeScope({ children }: { children: ReactNode }) {
  return (
    <div data-theme="after-hours" className="min-h-screen bg-background">
      {children}
    </div>
  );
}
