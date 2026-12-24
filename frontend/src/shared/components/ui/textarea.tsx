import * as React from "react";
import { cn } from "@/shared/utils/cn";

export type TextareaProps = React.TextareaHTMLAttributes<HTMLTextAreaElement>;

export const Textarea = React.forwardRef<HTMLTextAreaElement, TextareaProps>(
  ({ className, ...props }, ref) => {
    return (
      <textarea
        className={cn(
          "flex min-h-[80px] w-full surface-well rounded-md border border-input px-3 py-2 text-sm",
          "ring-offset-background placeholder:text-muted-foreground",
          "focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2",
          "disabled:cursor-not-allowed disabled:opacity-50",
          // Error state by construction: a field marked aria-invalid looks invalid (slice 6a). Its border takes the
          // destructive *text* colour (PD127), 3:1 or more on every surface a field renders on; the destructive *fill*
          // measured 1.77:1 as a border in dark (D55-C1, WCAG 1.4.11).
          "aria-invalid:border-destructive-text aria-invalid:focus-visible:ring-destructive-text",
          className
        )}
        ref={ref}
        {...props}
      />
    );
  }
);

Textarea.displayName = "Textarea";
