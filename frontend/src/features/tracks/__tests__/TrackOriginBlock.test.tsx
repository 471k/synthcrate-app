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

  it("with no declaration, shows the detected part only", () => {
    render(<TrackOriginBlock provenance={null} detection={SCORED} />);
    expect(screen.getByRole("heading", { level: 2, name: "How this track was made" })).toBeInTheDocument();
    expect(screen.queryByRole("group", { name: "Declared by the creator" })).not.toBeInTheDocument();
    expect(screen.getAllByRole("heading", { level: 3 }).map((h) => h.textContent)).toEqual(["Detected"]);
    expect(within(detected()).getByText("75% AI involvement")).toBeInTheDocument();
  });
});
