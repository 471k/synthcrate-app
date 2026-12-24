import { describe, it, expect } from "vitest";
import { render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { RecordArt } from "@/shared/components/RecordArt";
import indexCss from "../../../index.css?raw";
import { parseCssBlocks } from "@/test/contrast";

const COVER = "https://cdn.example/covers/tidal.webp";
const flares = () => [screen.getByTestId("record-flare-label"), screen.getByTestId("record-flare-rim")];

describe("RecordArt (D64, PD163)", () => {
  it("turns its rings only while its own track plays", () => {
    const { rerender } = render(<RecordArt coverUrl={COVER} playing={false} />);
    for (const ring of flares()) expect(ring).toHaveAttribute("data-playing", "false");
    rerender(<RecordArt coverUrl={COVER} playing />);
    for (const ring of flares()) expect(ring).toHaveAttribute("data-playing", "true");
    rerender(<RecordArt coverUrl={COVER} playing={false} />);
    for (const ring of flares()) expect(ring).toHaveAttribute("data-playing", "false");
  });

  it("hides everything but the sleeve's image from assistive technology", () => {
    const { container } = render(<RecordArt coverUrl={COVER} playing releaseTitle="Tidal" />);
    expect(screen.getAllByRole("img")).toHaveLength(1);
    expect(screen.getByRole("img", { name: "Cover of Tidal" })).toHaveAttribute("src", COVER);
    expect(screen.getByTestId("record-disc")).toHaveAttribute("aria-hidden", "true");
    for (const ring of flares()) expect(ring.closest('[aria-hidden="true"]')).not.toBeNull();
    expect(container.querySelectorAll("a, button, [tabindex]")).toHaveLength(0);
  });

  it("loads the cover at once, and ahead of the others only where the page asks for it", () => {
    const { container, rerender } = render(<RecordArt coverUrl={COVER} playing={false} />);
    const img = () => container.querySelector("img");
    expect(img()).toHaveAttribute("loading", "eager");
    expect(img()).not.toHaveAttribute("fetchpriority");
    expect(img()).toHaveAttribute("alt", "");
    rerender(<RecordArt coverUrl={COVER} playing={false} priority />);
    expect(img()).toHaveAttribute("fetchpriority", "high");
  });

  it("without a cover shows the release's own placeholder", () => {
    render(<RecordArt coverUrl={null} placeholderKey="tidal" playing={false} />);
    expect(screen.getByTestId("cover-placeholder")).toBeInTheDocument();
  });

  it("can link the sleeve, named by the release", () => {
    render(<MemoryRouter><RecordArt coverUrl={COVER} playing={false} releaseTitle="Tidal" to="/release/tidal" /></MemoryRouter>);
    expect(screen.getByRole("link", { name: "Cover of Tidal" })).toHaveAttribute("href", "/release/tidal");
  });
});

describe("the motion rule (index.css, PD163)", () => {
  const blocks = parseCssBlocks(indexCss);
  const at = (...path: string[]) =>
    blocks.find((b) => b.path.length === path.length && b.path.every((p, i) => p === path[i]))?.decls;

  it("a ring is paused by default, runs for data-playing, and has no animation under reduced motion", () => {
    expect(at("@utility flare")?.get("animation")).toBe("flare-turn var(--flare-turn, 13s) linear infinite var(--flare-way, normal) paused");
    expect(at("@utility flare", '&[data-playing="true"]')?.get("animation-play-state")).toBe("running");
    expect(at("@utility flare", "@media (prefers-reduced-motion: reduce)")?.get("animation")).toBe("none");
    // Phones: the rings stay still, measured (index.css says how much they cost).
    expect(at("@utility flare", "@variant max-page-md")?.get("animation")).toBe("none");
  });

  it("moves `transform` and nothing else", () => {
    expect([...(at("@keyframes flare-turn", "to")?.entries() ?? [])]).toEqual([["transform", "rotate(360deg)"]]);
  });
});
