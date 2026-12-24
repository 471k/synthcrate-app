import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";

import { TrackOriginBlock } from "@/features/tracks/components/TrackOriginBlock";
import { AI_DETECTION_HELP_HREF } from "@/features/tracks/components/AiDetectionPanel";
import type { PublicAiDetection, PublicProvenance } from "@/features/tracks/tracks.types";
import { v1Parts } from "./provenanceFixtures";

afterEach(cleanup);

const PROVENANCE: PublicProvenance = {
  generatorName: "Suno", generatorVersion: "v5", vocalsMode: "SyntheticVocals", humanEditing: [], disclosureText: null,
  summary: "Made with AI: Suno (v5). Fully AI.", parts: v1Parts("SyntheticVocals"), classification: "FullyAi",
};
const SCORED: PublicAiDetection = {
  state: "Scored", aiInvolvementPercent: 75, verdict: "Fully AI-generated", likelyGenerator: "Suno", vocalsAiPercent: 92,
  instrumentalAiPercent: 40, partialAnalysis: true, analyzedSeconds: 300, scannedAt: "2026-11-27T12:00:00Z", detectorVersion: "v4.3",
};
const EMPTY: PublicAiDetection = {
  state: "NotScanned", aiInvolvementPercent: null, verdict: null, likelyGenerator: null, vocalsAiPercent: null,
  instrumentalAiPercent: null, partialAnalysis: false, analyzedSeconds: null, scannedAt: null, detectorVersion: null,
};

function detected() {
  return screen.getByRole("group", { name: "Detected" });
}

describe("TrackOriginBlock (D39 LD1, LD2)", () => {
  it("is one section with an h2 and two h3s: declared first, label leading, then detected", () => {
    render(<TrackOriginBlock provenance={PROVENANCE} detection={SCORED} />);
    const block = screen.getByRole("region", { name: "How this track was made" });
    expect(within(block).getByRole("heading", { level: 2, name: "How this track was made" })).toBeInTheDocument();
    expect(within(block).getAllByRole("heading", { level: 3 }).map((h) => h.textContent)).toEqual(["Declared by the creator", "Detected"]);

    const declared = within(block).getByRole("group", { name: "Declared by the creator" });
    expect(declared.querySelector("p")).toHaveTextContent(/^Fully AI\./);
    expect(within(declared).queryByText(/AI involvement/)).not.toBeInTheDocument();
  });

  it("shows a scored result under Detected: the figure, the meter's name, verdict, generator, stems and the estimate note", () => {
    render(<TrackOriginBlock provenance={PROVENANCE} detection={SCORED} />);
    const part = detected();
    expect(within(part).getByText("75% AI involvement")).toBeInTheDocument();
    expect(within(part).getByRole("meter", { name: "AI involvement 75 percent" })).toHaveAttribute("aria-valuenow", "75");
    expect(within(part).getByText("Verdict: Fully AI-generated")).toBeInTheDocument();
    expect(within(part).getByText("Likely generator: Suno")).toBeInTheDocument();
    expect(within(part).getByText("Vocals: 92% AI · Instrumental: 40% AI")).toBeInTheDocument();
    expect(within(part).getByText(/Automated estimate by SH Labs, scanned .*2026, based on the first 5:00\. It can be wrong\./)).toBeInTheDocument();
    expect(within(part).getByRole("link", { name: "What this means" })).toHaveAttribute("href", AI_DETECTION_HELP_HREF);
  });

  it.each([
    ["Inconclusive", "Inconclusive. The detector wasn't confident enough to give a number."],
    ["NotScanned", "Not scanned yet."],
    ["Hidden", "The score for this track is under review."],
    ["UnderReview", "Detection under review."],
    ["Reviewed", "Reviewed: the creator's declaration stands."],
  ] as const)("shows the %s state as its line, with no number, still saying it is an estimate", (state, line) => {
    render(<TrackOriginBlock provenance={PROVENANCE} detection={{ ...EMPTY, state }} />);
    const part = detected();
    expect(within(part).getByText(line)).toBeInTheDocument();
    expect(within(part).queryByRole("meter")).not.toBeInTheDocument();
    expect(within(part).queryByText(/% AI involvement/)).not.toBeInTheDocument();
    expect(within(part).queryByText(/Verdict/)).not.toBeInTheDocument();
    expect(within(part).getByText(/Automated estimate by SH Labs\. It can be wrong\./)).toBeInTheDocument();
    expect(within(part).getByRole("link", { name: "What this means" })).toBeInTheDocument();
  });

  it("moves the listener tour's AI score anchor to the Detected part", () => {
    const { container } = render(<TrackOriginBlock provenance={PROVENANCE} detection={EMPTY} />);
    const anchors = container.querySelectorAll('[data-tour="listener-ai-score"]');
    expect(anchors).toHaveLength(1);
    expect(anchors[0]).toBe(detected());
  });

  it("puts each part on a plate of its own, side by side only when there are two (D64)", () => {
    const { unmount } = render(<TrackOriginBlock provenance={PROVENANCE} detection={SCORED} />);
    const plate = (name: string) => screen.getByRole("group", { name }).parentElement!;
    expect(plate("Declared by the creator")).toHaveClass("surface-plate");
    expect(plate("Detected")).toHaveClass("surface-plate");
    expect(plate("Detected").parentElement).toBe(plate("Declared by the creator").parentElement);
    expect(plate("Detected").parentElement).toHaveClass("page-lg:grid-cols-2");
    unmount();
    render(<TrackOriginBlock provenance={null} detection={SCORED} />);
    expect(plate("Detected").parentElement).not.toHaveClass("page-lg:grid-cols-2");
  });

  it("fills the detection meter with the text colour: not green, and not a colour of the five lines (D64)", () => {
    render(<TrackOriginBlock provenance={null} detection={SCORED} />);
    expect(screen.getByRole("meter").firstElementChild).toHaveClass("bg-foreground");
  });

  it("with no declaration, shows the detected part only", () => {
    render(<TrackOriginBlock provenance={null} detection={SCORED} />);
    expect(screen.getByRole("heading", { level: 2, name: "How this track was made" })).toBeInTheDocument();
    expect(screen.queryByRole("group", { name: "Declared by the creator" })).not.toBeInTheDocument();
    expect(screen.getAllByRole("heading", { level: 3 }).map((h) => h.textContent)).toEqual(["Detected"]);
    expect(within(detected()).getByText("75% AI involvement")).toBeInTheDocument();
  });
});

describe("TrackOriginBlock five lines (D58 PD131)", () => {
  const MIXED: PublicProvenance = {
    ...PROVENANCE,
    classification: "AiAssisted",
    parts: [
      { part: "PostProduction", origin: "Human", toolName: null },
      { part: "Composition", origin: "AiGenerated", toolName: "Udio" },
      { part: "Lyrics", origin: "Human", toolName: null },
      { part: "Vocals", origin: "AiAssisted", toolName: null },
      { part: "Instrumentation", origin: "NotApplicable", toolName: null },
    ],
  };

  function declaredList() {
    return screen.getByRole("group", { name: "Declared by the creator" }).querySelector("dl")!;
  }

  it("draws five lanes, one per part in order, each matching its declared origin", () => {
    render(<TrackOriginBlock provenance={MIXED} detection={EMPTY} seed="t1" />);
    const lines = screen.getAllByTestId("provenance-line");
    expect(lines.map((l) => l.getAttribute("data-origin"))).toEqual(["AiGenerated", "Human", "AiAssisted", "NotApplicable", "Human"]);
    for (const line of lines) {
      expect(line).toHaveAttribute("aria-hidden", "true");
      expect(line.parentElement?.tagName).toBe("DD");
      expect(line.parentElement).toHaveAttribute("aria-hidden", "true");
    }
  });

  it("keeps the text rows as they were: the label and the tool's name in parentheses", () => {
    render(<TrackOriginBlock provenance={MIXED} detection={EMPTY} seed="t1" />);
    const dl = declaredList();
    expect(dl).toHaveAttribute("data-tour", "listener-provenance-lines");
    const texts = Array.from(dl.querySelectorAll("dt")).map((dt) => [dt.textContent, dt.nextElementSibling?.textContent]);
    expect(texts).toEqual([
      ["Generator", "Suno (v5)"],
      ["Composition", "Made by AI (Udio)"],
      ["Lyrics", "Made by a person"],
      ["Vocals", "AI-assisted"],
      ["Instruments", "None"],
      ["Mixing and mastering", "Made by a person"],
    ]);
    // A screen reader hears only the text: every line's cell is hidden.
    const visibleDds = Array.from(dl.querySelectorAll("dd")).filter((dd) => dd.getAttribute("aria-hidden") !== "true");
    expect(visibleDds).toHaveLength(6);
  });

  it("puts the line beside the value where the box has room, under it where it has not, and stacks everything in a very narrow one", () => {
    render(<TrackOriginBlock provenance={MIXED} detection={EMPTY} seed="t1" />);
    const dl = declaredList();
    expect(dl).toHaveClass("@[14rem]:grid-cols-[auto_minmax(0,1fr)]", "@[26rem]:grid-cols-[auto_minmax(0,1fr)_auto]");
    expect(dl.querySelector("dd")).toHaveClass("@[26rem]:col-span-2");
    for (const line of screen.getAllByTestId("provenance-line")) expect(line.parentElement).toHaveClass("@[14rem]:col-start-2", "@[26rem]:col-start-auto");
  });

  it("leaves the detected part unchanged", () => {
    render(<TrackOriginBlock provenance={MIXED} detection={SCORED} seed="t1" />);
    expect(within(detected()).queryByTestId("provenance-line")).not.toBeInTheDocument();
    expect(within(detected()).getByText("75% AI involvement")).toBeInTheDocument();
  });
});
