import { cn } from "@/shared/utils/cn";

interface WordmarkProps {
  /** Size, visibility and spacing only (e.g. "text-2xl", "max-[359px]:hidden"). The family and
   *  weight belong to the wordmark and are not overridable here. */
  className?: string;
  /** "full" (default) is the name; "monogram" is the letter "S" alone, hidden from assistive technology (the link
   *  around it carries the name). The monogram is a placeholder pending a real logo (UX6). */
  variant?: "full" | "monogram";
}

/**
 * The SynthCrate wordmark: Bodoni Moda 700 (docs/03, "wordmark only").
 *
 * This is the ONLY consumer of the `font-wordmark` utility / `--font-wordmark` token, which is
 * how "Bodoni is for the wordmark only" holds by construction rather than by discipline:
 * a second use is a visible, greppable change, and wordmarkFont.test.ts fails on it. Use this
 * component wherever the product name is shown as a brand mark (headers, auth cards). Plain
 * prose that merely mentions SynthCrate (the footer's copyright line, Help text) is not the
 * wordmark and stays in the body face.
 *
 * The `monogram` variant (UX6, 2026-11-28) replaced the header's tattoo-era pen icon: the same family and weight,
 * one letter, for screens too narrow for the full name.
 */
export function Wordmark({ className, variant = "full" }: WordmarkProps) {
  if (variant === "monogram") {
    return <span aria-hidden="true" className={cn(className, "font-wordmark font-bold")}>S</span>;
  }
  return <span className={cn(className, "font-wordmark font-bold")}>SynthCrate</span>;
}
