import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup } from "@testing-library/react";

import { ProvenanceBadge, ProvenancePanel } from "@/features/tracks/components/ProvenanceBadge";
import { CLASSIFICATION_EXPLANATIONS } from "@/features/tracks/provenanceParts";
import type { PublicProvenance } from "@/features/tracks/tracks.types";

afterEach(cleanup);

const BASE: PublicProvenance = {
  generatorName: "Suno",
  generatorVersion: "v5",
  vocalsMode: "MixedVocals",
  humanEditing: ["Edited", "Arranged"],
  disclosureText: "Mastered by hand.",
  summary: "Made with AI: Suno (v5). AI-assisted. A mix of human and AI-generated vocals. Edited and arranged by a person.",
  // Sent out of order on purpose: the panel shows the fixed order.
  parts: [
    { part: "PostProduction", origin: "Human", toolName: null },
    { part: "Composition", origin: "AiAssisted", toolName: null },
    { part: "Lyrics", origin: "NotApplicable", toolName: null },
    { part: "Vocals", origin: "AiAssisted", toolName: null },
    { part: "Instrumentation", origin: "AiGenerated", toolName: "Stem tool" },
  ],
  classification: "AiAssisted",
};

function valueOf(term: string) {
  return screen.getByText(term, { selector: "dt" }).nextElementSibling;
}

describe("ProvenancePanel (D31)", () => {
  it("shows the label with what it means, then every part in order with its origin and tool", () => {
    render(<ProvenancePanel provenance={BASE} />);
    expect(screen.getByText("AI-assisted.")).toBeInTheDocument();
    expect(screen.getByText(CLASSIFICATION_EXPLANATIONS.AiAssisted)).toBeInTheDocument();

    const terms = screen.getAllByRole("term").map((t) => t.textContent);
    expect(terms).toEqual(["Generator", "Composition", "Lyrics", "Vocals", "Instruments", "Mixing and mastering"]);
    expect(valueOf("Composition")).toHaveTextContent("AI-assisted");
    expect(valueOf("Lyrics")).toHaveTextContent("None");
    expect(valueOf("Instruments")).toHaveTextContent("Made by AI (Stem tool)");
    expect(valueOf("Mixing and mastering")).toHaveTextContent("Made by a person");
    expect(screen.getByText("Mastered by hand.")).toBeInTheDocument();
    expect(screen.getByText("Declared by the creator.")).toBeInTheDocument();
  });

  it("explains Fully AI", () => {
    render(<ProvenancePanel provenance={{ ...BASE, classification: "FullyAi" }} />);
    expect(screen.getByText("Fully AI.")).toBeInTheDocument();
    expect(screen.getByText(CLASSIFICATION_EXPLANATIONS.FullyAi)).toBeInTheDocument();
  });

  it("shows no label when none was computed", () => {
    render(<ProvenancePanel provenance={{ ...BASE, classification: null }} />);
    expect(screen.queryByText("AI-assisted.")).not.toBeInTheDocument();
    expect(screen.queryByText("Fully AI.")).not.toBeInTheDocument();
  });

  it("leaves the badge as it was", () => {
    render(<ProvenanceBadge provenance={BASE} />);
    expect(screen.getByText("Made with AI: Suno")).toHaveAttribute("title", BASE.summary);
  });
});
