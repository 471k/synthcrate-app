import { useEffect } from "react";
import { useLocation } from "react-router-dom";

/** How long a page may take to grow before the place it was left at is given up. */
const GIVE_UP_MS = 10_000;

/** What a visitor does to take over the page. Dragging the scrollbar fires none of these: the scroll listener sees that. */
const VISITOR_INPUTS = ["wheel", "touchstart", "pointerdown", "keydown"] as const;

const near = (a: number, b: number) => Math.abs(a - b) <= 1;

/**
 * Finishes what `ScrollRestoration` starts (D67). The router scrolls to the saved place once, when the route renders.
 * A list is still its loading rows then, and a page can't scroll past its end, so the browser stops short; the rows
 * arrive, the page grows, and nothing scrolls again. This waits until the page is tall enough and scrolls there once.
 *
 * `readTarget` gives the router's saved place for the current page: a number only when the visitor came back to it.
 * The visitor always wins: any input, or any move that isn't the router's own or the page's, ends the wait.
 */
export function useHoldRestoredScroll(readTarget: () => number | false | null) {
  const { key } = useLocation();

  useEffect(() => {
    const target = readTarget();
    if (typeof target !== "number" || near(window.scrollY, target)) return;

    const furthest = () => document.documentElement.scrollHeight - window.innerHeight;
    // Where the page rests while it waits. Unknown until the first resize report, which follows the first layout.
    let resting: number | null = null;

    const onResize = () => {
      // 1 px of slack: a place saved at the very end of a page can be a fraction past what whole pixels add up to.
      if (furthest() < target - 1) {
        // The page itself may have moved the position with this resize (it got shorter, or the browser kept what is
        // on screen in place). The visitor's own scroll events come earlier in the frame, so they aren't hidden here.
        resting = window.scrollY;
        return;
      }
      stop();
      window.scrollTo(0, target);
    };

    const onScroll = () => {
      const position = window.scrollY;
      // The router's own restore can come after this effect. It lands on the saved place or, short of it, on the end.
      if (near(position, Math.min(target, furthest()))) resting = position;
      else if (resting !== null && !near(position, resting)) stop();
    };

    const observer = new ResizeObserver(onResize);
    const timer = window.setTimeout(() => stop(), GIVE_UP_MS);
    function stop() {
      observer.disconnect();
      window.clearTimeout(timer);
      window.removeEventListener("scroll", onScroll);
      for (const type of VISITOR_INPUTS) window.removeEventListener(type, stop);
    }

    window.addEventListener("scroll", onScroll, { passive: true });
    for (const type of VISITOR_INPUTS) window.addEventListener(type, stop, { passive: true });
    observer.observe(document.body);
    return stop;
  }, [key, readTarget]);
}
