import { act, render } from "@testing-library/react";
import { MemoryRouter, useNavigate } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useHoldRestoredScroll } from "../useHoldRestoredScroll";

// D67. The page's height, the scroll position and the resize reports are stubs here (jsdom lays nothing out), so each
// rule can be driven by itself. The real browser is e2e/scroll-restoration.spec.ts.

const WINDOW_HEIGHT = 600;
const observers = new Set<FakeResizeObserver>();
const scrollTo = vi.fn<(x: number, y: number) => void>();
let pageHeight = 0;
let position = 0;

class FakeResizeObserver {
  private readonly report: () => void;
  constructor(report: () => void) {
    this.report = report;
  }
  observe() {
    observers.add(this);
  }
  unobserve() {}
  disconnect() {
    observers.delete(this);
  }
  fire() {
    this.report();
  }
}

/** The page gets this tall, and the browser reports it. */
const grow = (height: number) => act(() => {
  pageHeight = height;
  for (const observer of [...observers]) observer.fire();
});
/** Something moves the page, and the browser says so. */
const move = (to: number) => act(() => {
  position = to;
  window.dispatchEvent(new Event("scroll"));
});

function Page({ readTarget }: { readTarget: () => number | false | null }) {
  const go = useNavigate();
  useHoldRestoredScroll(readTarget);
  return <button onClick={() => { void go("/artist/maria-silva"); }}>open the creator</button>;
}
const open = (target: number | false | null) => {
  const readTarget = vi.fn<() => number | false | null>(() => target);
  const view = render(<MemoryRouter initialEntries={["/discover"]}><Page readTarget={readTarget} /></MemoryRouter>);
  return { ...view, readTarget };
};

/** The state this is for: saved at 500, the loading rows leave 221 to scroll, and the router stopped there. */
const openShortPage = () => {
  pageHeight = WINDOW_HEIGHT + 221;
  position = 221;
  const view = open(500);
  grow(pageHeight);
  return view;
};

beforeEach(() => {
  observers.clear();
  pageHeight = WINDOW_HEIGHT;
  position = 0;
  scrollTo.mockReset().mockImplementation((_x, y) => { position = y; });
  vi.stubGlobal("ResizeObserver", FakeResizeObserver);
  vi.stubGlobal("innerHeight", WINDOW_HEIGHT);
  vi.stubGlobal("scrollTo", scrollTo);
  vi.spyOn(window, "scrollY", "get").mockImplementation(() => position);
  vi.spyOn(document.documentElement, "scrollHeight", "get").mockImplementation(() => pageHeight);
});
afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe("useHoldRestoredScroll", () => {
  it("scrolls to the saved place once the page is tall enough, straight there and only once", () => {
    openShortPage();
    grow(WINDOW_HEIGHT + 300);
    grow(WINDOW_HEIGHT + 498);
    expect(scrollTo).not.toHaveBeenCalled();

    grow(WINDOW_HEIGHT + 1400);
    expect(scrollTo.mock.calls).toEqual([[0, 500]]);

    grow(WINDOW_HEIGHT + 2000);
    expect(scrollTo).toHaveBeenCalledTimes(1);
    expect(observers.size).toBe(0);
  });

  it("reaches a place saved at the very end of the page, a fraction of a pixel past whole numbers", () => {
    position = 221;
    open(500.4);
    grow(WINDOW_HEIGHT + 500);
    expect(scrollTo.mock.calls).toEqual([[0, 500.4]]);
  });

  it.each(["wheel", "touchstart", "pointerdown", "keydown"])("gives way to the visitor: %s", (type) => {
    openShortPage();
    act(() => { window.dispatchEvent(new Event(type)); });
    grow(WINDOW_HEIGHT + 1400);
    expect(scrollTo).not.toHaveBeenCalled();
    expect(observers.size).toBe(0);
  });

  it("gives way when the position moves without an input (the scrollbar), but not for one pixel", () => {
    openShortPage();
    move(220);
    expect(observers.size).toBe(1);
    move(180);
    expect(observers.size).toBe(0);
    grow(WINDOW_HEIGHT + 1400);
    expect(scrollTo).not.toHaveBeenCalled();
  });

  it("doesn't take the router's own late restore for the visitor", () => {
    pageHeight = WINDOW_HEIGHT + 221;
    open(500);
    grow(pageHeight);
    move(221);
    grow(WINDOW_HEIGHT + 1400);
    expect(scrollTo.mock.calls).toEqual([[0, 500]]);
  });

  it("doesn't take the page's own shift for the visitor: a resize moves the position first, then the event comes", () => {
    openShortPage();
    position = 260;
    grow(WINDOW_HEIGHT + 400);
    move(260);
    grow(WINDOW_HEIGHT + 1400);
    expect(scrollTo.mock.calls).toEqual([[0, 500]]);
  });

  it.each([["a new page or a hash link", null], ["a refresh of the same page", false]] as const)("does nothing on %s", (_name, target) => {
    open(target);
    expect(observers.size).toBe(0);
    grow(WINDOW_HEIGHT + 1400);
    expect(scrollTo).not.toHaveBeenCalled();
  });

  it("does nothing when the router already got there", () => {
    pageHeight = WINDOW_HEIGHT + 1400;
    position = 500;
    open(500);
    expect(observers.size).toBe(0);
    expect(scrollTo).not.toHaveBeenCalled();
  });

  it("gives up after 10 seconds", () => {
    vi.useFakeTimers();
    openShortPage();
    act(() => { vi.advanceTimersByTime(9_999); });
    expect(observers.size).toBe(1);
    act(() => { vi.advanceTimersByTime(1); });
    expect(observers.size).toBe(0);
    grow(WINDOW_HEIGHT + 1400);
    expect(scrollTo).not.toHaveBeenCalled();
  });

  it("leaves a list that is shorter now where the browser stopped", () => {
    vi.useFakeTimers();
    openShortPage();
    grow(WINDOW_HEIGHT + 310);
    act(() => { vi.advanceTimersByTime(10_000); });
    expect(scrollTo).not.toHaveBeenCalled();
    expect(position).toBe(221);
  });

  it("stops when the visitor opens another page, and asks again there", () => {
    const { readTarget, getByRole } = openShortPage();
    readTarget.mockReturnValue(null);
    // A synthetic click has no pointerdown, so what stops the wait here is leaving the page.
    act(() => { getByRole("button").click(); });
    expect(readTarget).toHaveBeenCalledTimes(2);
    expect(observers.size).toBe(0);
    grow(WINDOW_HEIGHT + 1400);
    expect(scrollTo).not.toHaveBeenCalled();
  });

  it("stops when it is taken off the page, and writes no style", () => {
    const { unmount } = openShortPage();
    expect(document.documentElement.getAttribute("style")).toBeNull();
    expect(document.body.getAttribute("style")).toBeNull();
    unmount();
    expect(observers.size).toBe(0);
  });
});
