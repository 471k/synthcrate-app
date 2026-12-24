import type { ReactNode } from "react";

/**
 * The box around every SPA page, rendered in `main.tsx` around the router, the toaster and the banners. It paints the
 * canvas (`bg-background`) and is at least as tall as the screen. Since D63 it carries no palette: the Pressing values are
 * on `:root` (index.css), so portals, toasts and the page before React mounts have them too. Embeds and the crawler shell
 * are API-rendered, don't load index.css, and stay neutral.
 */
export function AppThemeScope({ children }: { children: ReactNode }) {
  return (
    <div className="min-h-screen bg-background">
      {children}
    </div>
  );
}
