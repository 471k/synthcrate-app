import { Link } from "react-router-dom";
import { cn } from "@/shared/utils/cn";

/**
 * Links that look like `TabsList` (a channel with a raised key for the open one, D63) but go to pages of their own (D64):
 * the three charts, a search's result types. A named `<nav>` whose open link has `aria-current="page"`, not `role="tab"`:
 * each has its own address. 44 px targets; the strip wraps on a narrow screen instead of scrolling.
 */
export function LinkTabs({ label, items, className }: {
  label: string;
  items: readonly { to: string; label: string; current: boolean }[];
  className?: string;
}) {
  return (
    <nav aria-label={label} className={cn("surface-well inline-flex max-w-full flex-wrap gap-1 rounded-md p-1", className)}>
      {items.map((item) => (
        <Link key={item.to} to={item.to} aria-current={item.current ? "page" : undefined}
          className={cn(
            "inline-flex min-h-11 items-center rounded-sm px-4 text-sm font-medium text-muted-foreground transition-colors hover:text-foreground",
            "focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-ring",
            // The edge is an inset ring, so the open link keeps its size; forced colours drop rings, so it is underlined there.
            item.current && "key-raised bg-secondary text-foreground inset-ring inset-ring-input forced-colors:underline",
          )}>
          {item.label}
        </Link>
      ))}
    </nav>
  );
}
