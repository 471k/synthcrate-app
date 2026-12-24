/**
 * A track's title in the headline face (D64): one size for a short title, one step smaller over 28 characters and two
 * over 60, so a long title takes more lines and never pushes the rest off the first screen. In rem, so it follows the
 * reader's text size. The class strings are written out whole so Tailwind generates them.
 */
const STEPS = {
  /** The home page's first screen: 48 px, 64 from page-md, 84 from page-lg. */
  home: [
    "text-[3rem] page-md:text-[4rem] page-lg:text-[5.25rem]",
    "text-[2.5rem] page-md:text-[3rem] page-lg:text-[4rem]",
    "text-[2rem] page-md:text-[2.5rem] page-lg:text-[3rem]",
  ],
  /** The track page: 40 px, 64 from page-lg. */
  track: [
    "text-[2.5rem] page-lg:text-[4rem]",
    "text-[2rem] page-lg:text-[3rem]",
    "text-[1.75rem] page-lg:text-[2.5rem]",
  ],
} as const;

export function titleSizeClass(title: string, page: keyof typeof STEPS): string {
  const step = title.length > 60 ? 2 : title.length > 28 ? 1 : 0;
  return STEPS[page][step];
}
