import { describe, it, expect, afterEach } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import { FIVE_PARTS_HELP_HREF } from "@/shared/constants/help";
import { ProvenanceLines } from "@/features/tracks/components/ProvenanceLines";
import { ProvenanceLine } from "@/features/tracks/components/ProvenanceLine";
import { ProvenanceLinesKey } from "@/features/tracks/components/ProvenanceLinesKey";
import { laneCentre, parsePartOrigins, STROKE_CAP } from "@/features/tracks/components/provenanceLinePaths";
import { ORIGIN_ORDER, ORIGIN_SHORT_LABELS } from "@/features/tracks/provenanceParts";

afterEach(cleanup);

const MIXED = parsePartOrigins("AHSNH")!;

/** Every element of a drawing, checked for an inline style (CSP: style-src without 'unsafe-inline'). */
function expectNoInlineStyle(root: Element) {
  expect(root.hasAttribute("style")).toBe(false);
  for (const el of Array.from(root.querySelectorAll("*"))) expect(el.hasAttribute("style")).toBe(false);
}

describe("ProvenanceLines (D58 PD133)", () => {
  it("draws five lanes, decorative and out of the tab order, with no inline style", () => {
    const { container } = render(<ProvenanceLines origins={MIXED} seed="t1" pitch={8} width={96} className="h-10 w-24" />);
    const svg = screen.getByTestId("provenance-lines");
    expect(svg).toHaveAttribute("aria-hidden", "true");
    expect(svg).toHaveAttribute("focusable", "false");
    expect(svg).toHaveAttribute("viewBox", "0 0 96 40");
    expect(svg).toHaveAttribute("preserveAspectRatio", "none");
    expect(svg).toHaveClass("h-10", "w-24");
    expect(svg.querySelectorAll(":scope > g")).toHaveLength(5);
    expectNoInlineStyle(container);
  });

  it("colours AI and person strokes with the line tokens, and leaves the end ticks in the inherited ink", () => {
    render(<ProvenanceLines origins={MIXED} seed="t1" pitch={8} width={96} />);
    const lanes = Array.from(screen.getByTestId("provenance-lines").querySelectorAll(":scope > g"));
    const kinds = (g: Element) => Array.from(g.querySelectorAll("path")).map((p) => p.getAttribute("data-kind"));
    expect(kinds(lanes[0])).toEqual(["ai"]);
    expect(kinds(lanes[1])).toEqual(["person"]);
    expect(new Set(kinds(lanes[2]))).toEqual(new Set(["ai", "person"]));
    expect(kinds(lanes[3])).toEqual(["tick", "tick"]);
    expect(kinds(lanes[4])).toEqual(["person"]);
    for (const path of Array.from(document.querySelectorAll("path"))) {
      expect(path).toHaveAttribute("stroke", "currentColor");
      expect(path).toHaveAttribute("vector-effect", "non-scaling-stroke");
      expect(path).toHaveAttribute("fill", "none");
      const kind = path.getAttribute("data-kind");
      if (kind === "ai") expect(path).toHaveClass("text-line-ai");
      if (kind === "person") expect(path).toHaveClass("text-line-person");
      if (kind === "tick") expect(path.getAttribute("class")).toBeNull();
    }
  });

  it("keeps every stroke at or under 0.52 of the pitch at the row's pitches", () => {
    for (const pitch of [7, 8]) {
      cleanup();
      render(<ProvenanceLines origins={parsePartOrigins("HSHSH")!} seed="t1" pitch={pitch} width={96} />);
      for (const path of Array.from(document.querySelectorAll("path"))) {
        expect(Number(path.getAttribute("stroke-width"))).toBeLessThanOrEqual(STROKE_CAP * pitch);
      }
    }
  });

  it("offsets each lane by one pitch", () => {
    render(<ProvenanceLines origins={MIXED} seed="t1" pitch={7} width={160} />);
    const lanes = Array.from(screen.getByTestId("provenance-lines").querySelectorAll(":scope > g"));
    expect(lanes.map((g) => g.getAttribute("transform"))).toEqual([null, "translate(0 7)", "translate(0 14)", "translate(0 21)", "translate(0 28)"]);
  });

  it("draws the same markup for the same track on every render", () => {
    const first = render(<ProvenanceLines origins={MIXED} seed="t1" pitch={8} width={96} />).container.innerHTML;
    cleanup();
    expect(render(<ProvenanceLines origins={MIXED} seed="t1" pitch={8} width={96} />).container.innerHTML).toBe(first);
  });
});

describe("ProvenanceLine (D58)", () => {
  it("draws one lane per origin, aria-hidden, and a faint rule when no origin is chosen", () => {
    for (const origin of ORIGIN_ORDER) {
      cleanup();
      const { container } = render(<ProvenanceLine origin={origin} seed="t1" index={2} pitch={12} width={96} />);
      const svg = screen.getByTestId("provenance-line");
      expect(svg).toHaveAttribute("aria-hidden", "true");
      expect(svg).toHaveAttribute("data-origin", origin);
      expect(svg).toHaveAttribute("viewBox", "0 0 96 12");
      expectNoInlineStyle(container);
    }
    cleanup();
    render(<ProvenanceLine origin={null} seed="t1" index={0} pitch={12} width={96} />);
    const svg = screen.getByTestId("provenance-line");
    expect(svg).toHaveAttribute("data-origin", "unset");
    const paths = svg.querySelectorAll("path");
    expect(paths).toHaveLength(1);
    expect(paths[0]).toHaveClass("text-rule");
    expect(paths[0]).toHaveAttribute("data-kind", "unset");
  });

  it("matches the same lane of the track's strip", () => {
    render(<>
      <ProvenanceLines origins={MIXED} seed="t9" pitch={12} width={96} />
      <ProvenanceLine origin="Human" seed="t9" index={1} pitch={12} width={96} />
    </>);
    const laneInStrip = screen.getByTestId("provenance-lines").querySelectorAll(":scope > g")[1].querySelector("path")!;
    const single = screen.getByTestId("provenance-line").querySelector("path")!;
    expect(single.getAttribute("d")).toBe(laneInStrip.getAttribute("d"));
  });
});

describe("ProvenanceLinesKey (D58)", () => {
  it("is real text, read out: the sentence and the four origins with their labels, swatches hidden", () => {
    render(<ProvenanceLinesKey />);
    const key = screen.getByTestId("provenance-lines-key");
    expect(key).not.toHaveAttribute("aria-hidden");
    expect(within(key).getByText("Five lines show who made each part:")).toBeInTheDocument();
    const items = screen.getAllByRole("listitem");
    expect(items.map((li) => li.textContent)).toEqual([
      ORIGIN_SHORT_LABELS.AiGenerated, ORIGIN_SHORT_LABELS.Human, ORIGIN_SHORT_LABELS.AiAssisted, ORIGIN_SHORT_LABELS.NotApplicable,
    ]);
    for (const svg of Array.from(key.querySelectorAll("svg"))) expect(svg).toHaveAttribute("aria-hidden", "true");
    expectNoInlineStyle(key);
  });

  // PD156: the key explains itself, and the rest is one plain link away (the manual is outside the SPA).
  it("ends with a link to the manual's section on the five parts", () => {
    render(<ProvenanceLinesKey />);
    const link = within(screen.getByTestId("provenance-lines-key")).getByRole("link", { name: "What the five parts are" });
    expect(link).toHaveAttribute("href", "/user-manual/index.html#listener-ai-labels");
    expect(link).toHaveAttribute("href", FIVE_PARTS_HELP_HREF);
  });
});

describe("five-lines weights in the markup (D59 PD135)", () => {
  it("gives an AI stroke stroke-width 1 and a person stroke 2.4, in a strip and in a single line", () => {
    render(<>
      <ProvenanceLines origins={MIXED} seed="t1" pitch={8} width={96} />
      <ProvenanceLine origin="AiAssisted" seed="t1" index={2} pitch={12} width={96} />
    </>);
    const ai = Array.from(document.querySelectorAll('path[data-kind="ai"]'));
    const person = Array.from(document.querySelectorAll('path[data-kind="person"]'));
    expect(ai.length).toBeGreaterThan(0);
    expect(person.length).toBeGreaterThan(0);
    for (const p of ai) expect(p).toHaveAttribute("stroke-width", "1");
    for (const p of person) expect(p).toHaveAttribute("stroke-width", "2.4");
  });

  it("draws the unset lane's rule on the lane centre", () => {
    render(<ProvenanceLine origin={null} seed="t1" index={0} pitch={12} width={96} />);
    expect(screen.getByTestId("provenance-line").querySelector("path")).toHaveAttribute("d", `M0 ${laneCentre(12)}H96`);
    expect(laneCentre(12)).toBe(6.5);
  });
});

