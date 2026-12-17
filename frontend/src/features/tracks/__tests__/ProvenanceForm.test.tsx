import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
import userEvent, { type UserEvent } from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { ProvenanceForm } from "@/features/tracks/components/ProvenanceForm";
import { SUSPENDED_NOTICE_ID } from "@/features/artists/suspendedCreator";
import { MESSAGES, PART_LABELS, PART_ORDER } from "@/features/tracks/provenanceParts";
import type { CreatorTrackProvenance, PartOrigin, ProvenancePart, SaveTrackProvenanceRequest } from "@/features/tracks/tracks.types";
import { v1Parts } from "./provenanceFixtures";

const API = "http://localhost/api/v1";
const GENERATORS = [
  { id: "g-suno", name: "Suno", slug: "suno", isOther: false },
  { id: "g-other", name: "Other", slug: "other", isOther: true },
];
const WORDING = {
  version: 0,
  text: "[PLACEHOLDER: Legal wording pending] I confirm this track does not impersonate a real artist.",
  isPlaceholder: true,
  effectiveFrom: "2026-11-27T00:00:00Z",
};
const EMPTY: CreatorTrackProvenance = { trackId: "t1", provenance: null, currentAttestation: WORDING, attestationIsCurrent: false };
const SAVED: CreatorTrackProvenance = {
  trackId: "t1",
  provenance: {
    generatorId: "g-suno", generatorName: "Suno", generatorVersion: "v5", otherGeneratorName: null,
    vocalsMode: "HumanVocals", humanEditing: [], disclosureText: null, attestationVersion: 0,
    attestedAt: "2026-12-03T10:00:00Z", isComplete: true,
    parts: v1Parts("HumanVocals").map((p) => (p.part === "Instrumentation" ? { ...p, toolName: "Stem tool" } : p)),
    classification: "AiAssisted", generatorPlan: "Pro", downloadChannel: "GeneratorApp",
  },
  currentAttestation: WORDING,
  attestationIsCurrent: true,
};

let saved: SaveTrackProvenanceRequest | null = null;
let current: CreatorTrackProvenance = EMPTY;
const server = setupServer(
  http.get(`${API}/creator/tracks/t1/provenance`, () => HttpResponse.json(current)),
  http.get(`${API}/ai-generators`, () => HttpResponse.json(GENERATORS)),
  http.put(`${API}/creator/tracks/t1/provenance`, async ({ request }) => {
    saved = (await request.json()) as SaveTrackProvenanceRequest;
    return HttpResponse.json({ ...EMPTY, attestationIsCurrent: true });
  }),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); saved = null; current = EMPTY; });
afterAll(() => server.close());

function renderForm(suspended = false) {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  render(<Provider store={store}><ProvenanceForm trackId="t1" suspended={suspended} /></Provider>);
}

const ALL_AI: Record<ProvenancePart, PartOrigin> = {
  Composition: "AiGenerated", Lyrics: "AiGenerated", Vocals: "AiGenerated", Instrumentation: "AiGenerated", PostProduction: "AiGenerated",
};

async function fillBasics(user: UserEvent) {
  await user.selectOptions(await screen.findByLabelText("AI generator"), "g-suno");
  await user.type(screen.getByLabelText("Version"), "v5");
  await user.type(screen.getByLabelText("Plan"), "Pro");
  await user.selectOptions(screen.getByLabelText("Where you downloaded it"), "GeneratorWebsite");
  await user.click(screen.getByRole("checkbox", { name: /impersonate/i }));
}

async function setParts(user: UserEvent, origins: Partial<Record<ProvenancePart, PartOrigin>>) {
  for (const [part, origin] of Object.entries({ ...ALL_AI, ...origins }) as [ProvenancePart, PartOrigin][]) {
    await user.selectOptions(screen.getByLabelText(PART_LABELS[part]), origin);
  }
}

async function submitWith(origins: Partial<Record<ProvenancePart, PartOrigin>>) {
  const user = userEvent.setup();
  renderForm();
  await fillBasics(user);
  await setParts(user, origins);
  await user.click(screen.getByRole("button", { name: /save provenance/i }));
  return user;
}

describe("ProvenanceForm", () => {
  it("shows a loading state, then the form with the placeholder marker", async () => {
    renderForm();
    expect(screen.getByRole("status")).toHaveTextContent(/loading/i);
    expect(await screen.findByLabelText("AI generator")).toBeInTheDocument();
    expect(screen.getByText(/placeholder wording/i)).toBeInTheDocument();
  });

  it("shows an error with a retry when loading fails", async () => {
    server.use(http.get(`${API}/creator/tracks/t1/provenance`, () => new HttpResponse(null, { status: 500 })));
    renderForm();
    expect(await screen.findByText(/could not be loaded/i)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /try again/i })).toBeInTheDocument();
  });

  it("explains the empty generator list", async () => {
    server.use(http.get(`${API}/ai-generators`, () => HttpResponse.json([])));
    renderForm();
    expect(await screen.findByText(/no ai generators are on the list/i)).toBeInTheDocument();
  });

  it("starts a first save empty, with the plan hint and every part to choose", async () => {
    renderForm();
    const plan = await screen.findByLabelText("Plan");
    expect(plan).toHaveValue("");
    expect(plan).toHaveAccessibleDescription(/for example Free or Pro\. "unknown" is fine\./);
    expect(screen.getByRole("group", { name: "How each part was made" })).toBeInTheDocument();
    for (const label of Object.values(PART_LABELS)) expect(screen.getByLabelText(label)).toHaveValue("");
    expect(screen.getByText("Say how each part was made to see the track's label.")).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "The generator's API" })).toBeInTheDocument();
    expect(screen.getAllByRole("option", { name: "AI-assisted (a person and AI together)" })).toHaveLength(5);
  });

  it("lists every missing field, plan, channel and parts included, and saves nothing", async () => {
    const user = userEvent.setup();
    renderForm();
    await user.click(await screen.findByRole("button", { name: /save provenance/i }));
    expect(await screen.findAllByText(/choose the ai generator/i)).not.toHaveLength(0);
    expect(screen.getAllByText(MESSAGES.planRequired)).not.toHaveLength(0);
    expect(screen.getAllByText(MESSAGES.channelRequired)).not.toHaveLength(0);
    expect(screen.getAllByText("Choose how this part was made.").length).toBeGreaterThanOrEqual(5);
    expect(screen.getAllByText(/accept the attestation to save/i)).not.toHaveLength(0);
    expect(saved).toBeNull();
  });

  it("shows the saved parts, plan, channel and tool, and the saved label", async () => {
    current = SAVED;
    renderForm();
    expect(await screen.findByLabelText("Plan")).toHaveValue("Pro");
    expect(screen.getByLabelText("Where you downloaded it")).toHaveValue("GeneratorApp");
    expect(screen.getByLabelText(PART_LABELS.Vocals)).toHaveValue("Human");
    expect(screen.getByLabelText(PART_LABELS.Composition)).toHaveValue("AiGenerated");
    const tools = screen.getAllByLabelText("Different tool for this part (optional)");
    expect(tools.map((t) => (t as HTMLInputElement).value)).toContain("Stem tool");
    expect(screen.getByText("This track will be labelled AI-assisted")).toBeInTheDocument();
  });

  it("warns when the saved attestation is stale", async () => {
    current = { ...SAVED, attestationIsCurrent: false };
    renderForm();
    expect(await screen.findByText(/attestation wording has changed since you last accepted it/i)).toBeInTheDocument();
  });

  it("shows the label live as the parts change", async () => {
    const user = userEvent.setup();
    renderForm();
    await screen.findByLabelText("AI generator");
    await setParts(user, {});
    const label = screen.getByTestId("provenance-live-label");
    expect(label).toHaveTextContent("This track will be labelled Fully AI");
    await user.selectOptions(screen.getByLabelText(PART_LABELS.Lyrics), "Human");
    await user.selectOptions(screen.getByLabelText(PART_LABELS.PostProduction), "Human");
    expect(label).toHaveTextContent("This track will be labelled Fully AI");
    await user.selectOptions(screen.getByLabelText(PART_LABELS.Vocals), "Human");
    expect(label).toHaveTextContent("This track will be labelled AI-assisted");
    expect(label).toHaveTextContent("Lyrics and mixing don't change the label.");
  });

  it("shows a tool field only for parts made by or with AI", async () => {
    const user = userEvent.setup();
    renderForm();
    await screen.findByLabelText("AI generator");
    expect(screen.queryByLabelText("Different tool for this part (optional)")).not.toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText(PART_LABELS.Vocals), "AiAssisted");
    expect(screen.getAllByLabelText("Different tool for this part (optional)")).toHaveLength(1);
    await user.selectOptions(screen.getByLabelText(PART_LABELS.Vocals), "Human");
    expect(screen.queryByLabelText("Different tool for this part (optional)")).not.toBeInTheDocument();
  });

  it.each([
    ["a composition marked None", { Composition: "NotApplicable" }, MESSAGES.compositionRequired],
    ["lyrics without vocals", { Vocals: "NotApplicable" }, MESSAGES.lyricsNeedVocals],
    ["no instruments and no vocals", { Lyrics: "NotApplicable", Vocals: "NotApplicable", Instrumentation: "NotApplicable" }, MESSAGES.instrumentsOrVocals],
    ["no part made by AI", { Composition: "AiAssisted", Lyrics: "Human", Vocals: "Human", Instrumentation: "AiAssisted", PostProduction: "Human" }, MESSAGES.aiOnly],
  ] as const)("refuses %s with the API's message", async (_name, origins, message) => {
    await submitWith(origins);
    expect(await screen.findAllByText(message)).not.toHaveLength(0);
    expect(saved).toBeNull();
  });

  it("requires a tool name for Other", async () => {
    const user = userEvent.setup();
    renderForm();
    await fillBasics(user);
    await user.selectOptions(screen.getByLabelText("AI generator"), "g-other");
    await setParts(user, {});
    await user.click(screen.getByRole("button", { name: /save provenance/i }));
    expect(await screen.findAllByText(/enter the name of the tool/i)).not.toHaveLength(0);
    expect(saved).toBeNull();
  });

  it("saves the parts, plan and channel, keeps tools only for AI parts, and announces it", async () => {
    const user = userEvent.setup();
    renderForm();
    await fillBasics(user);
    await setParts(user, { Vocals: "AiAssisted", PostProduction: "Human" });
    await user.type(screen.getByLabelText("Different tool for this part (optional)", { selector: "#prov-tool-Vocals" }), " ACE ");
    await user.click(screen.getByRole("button", { name: /save provenance/i }));

    await waitFor(() => expect(saved).not.toBeNull());
    expect(saved).toMatchObject({
      generatorId: "g-suno", generatorVersion: "v5", generatorPlan: "Pro", downloadChannel: "GeneratorWebsite",
      attestationVersion: 0, attested: true, otherGeneratorName: null,
    });
    expect(saved!.parts).toEqual([
      { part: "Composition", origin: "AiGenerated", toolName: null },
      { part: "Lyrics", origin: "AiGenerated", toolName: null },
      { part: "Vocals", origin: "AiAssisted", toolName: "ACE" },
      { part: "Instrumentation", origin: "AiGenerated", toolName: null },
      { part: "PostProduction", origin: "Human", toolName: null },
    ]);
    expect(saved).not.toHaveProperty("vocalsMode");
    expect(await screen.findByText("AI provenance saved.")).toBeInTheDocument();
  });

  it("shows the server's message when saving fails", async () => {
    server.use(http.put(`${API}/creator/tracks/t1/provenance`, () =>
      HttpResponse.json({ status: 422, message: "The attestation wording has changed." }, { status: 422 })));
    await submitWith({});
    expect(await screen.findByRole("alert")).toHaveTextContent("The attestation wording has changed.");
  });

  it("disables every new control while the creator is suspended", async () => {
    current = SAVED;
    renderForm(true);
    await screen.findByLabelText("Plan");
    const group = screen.getByRole("group", { name: "How each part was made" });
    for (const control of [
      screen.getByLabelText("Plan"),
      screen.getByLabelText("Where you downloaded it"),
      ...Object.values(PART_LABELS).map((l) => screen.getByLabelText(l)),
      within(group).getByDisplayValue("Stem tool"),
    ]) {
      expect(control).toBeDisabled();
    }
    expect(screen.getByLabelText("AI generator").closest("fieldset")).toHaveAttribute("aria-describedby", SUSPENDED_NOTICE_ID);
    expect(screen.getByRole("button", { name: /save provenance/i }).getAttribute("aria-describedby")?.split(" "))
      .toContain(SUSPENDED_NOTICE_ID);
  });
});

describe("ProvenanceForm five-lines preview (D58 PD131)", () => {
  function preview() {
    return screen.getByTestId("provenance-lines-preview");
  }
  function lanes() {
    return within(preview()).getAllByTestId("provenance-line");
  }

  it("sits inside the parts fieldset next to the live label, hidden from screen readers, every lane empty at first", async () => {
    renderForm();
    await screen.findByLabelText("AI generator");
    const fieldset = screen.getByRole("group", { name: "How each part was made" });
    expect(fieldset).toContainElement(preview());
    expect(preview()).toHaveAttribute("aria-hidden", "true");
    expect(preview().nextElementSibling).toBe(screen.getByTestId("provenance-live-label"));
    expect(lanes().map((l) => l.getAttribute("data-origin"))).toEqual(["unset", "unset", "unset", "unset", "unset"]);
    for (const lane of lanes()) {
      const paths = lane.querySelectorAll("path");
      expect(paths).toHaveLength(1);
      expect(paths[0]).toHaveClass("text-rule");
    }
  });

  it("changes a part's lane when its origin is chosen, and leaves the others alone", async () => {
    const user = userEvent.setup();
    renderForm();
    await screen.findByLabelText("AI generator");
    await user.selectOptions(screen.getByLabelText(PART_LABELS.Vocals), "Human");
    expect(lanes().map((l) => l.getAttribute("data-origin"))).toEqual(["unset", "unset", "Human", "unset", "unset"]);
    expect(lanes()[2].querySelector('path[data-kind="person"]')).toHaveClass("text-line-person");
    await user.selectOptions(screen.getByLabelText(PART_LABELS.Vocals), "AiAssisted");
    const kinds = Array.from(lanes()[2].querySelectorAll("path")).map((p) => p.getAttribute("data-kind"));
    expect(new Set(kinds)).toEqual(new Set(["ai", "person"]));
    await user.selectOptions(screen.getByLabelText(PART_LABELS.Lyrics), "NotApplicable");
    expect(Array.from(lanes()[1].querySelectorAll("path")).map((p) => p.getAttribute("data-kind"))).toEqual(["tick", "tick"]);
  });

  it("shows the saved choices on load", async () => {
    current = SAVED;
    renderForm();
    await screen.findByLabelText("Plan");
    expect(lanes().map((l) => l.getAttribute("data-origin"))).toEqual(PART_ORDER.map((part) => SAVED.provenance!.parts.find((p) => p.part === part)!.origin));
  });

  it("doesn't change what the live label announces", async () => {
    const user = userEvent.setup();
    renderForm();
    await screen.findByLabelText("AI generator");
    await setParts(user, {});
    const live = screen.getByTestId("provenance-live-label");
    expect(live).toHaveAttribute("aria-live", "polite");
    expect(live).toHaveTextContent(/^This track will be labelled Fully AI/);
    expect(live).not.toContainElement(preview());
    // Nothing in the preview is readable text for assistive technology.
    expect(preview().closest("[aria-live]")).toBeNull();
  });

  it.each([
    ["compositionRequired", { Composition: "NotApplicable" }],
    ["lyricsNeedVocals", { Lyrics: "AiGenerated", Vocals: "NotApplicable" }],
    ["instrumentsOrVocals", { Lyrics: "NotApplicable", Vocals: "NotApplicable", Instrumentation: "NotApplicable" }],
    ["aiOnly", { Composition: "Human", Lyrics: "Human", Vocals: "Human", Instrumentation: "Human", PostProduction: "Human" }],
  ] as const)("still shows the %s message word for word", async (key, origins) => {
    await submitWith(origins);
    const message = MESSAGES[key];
    expect((await screen.findAllByText(message)).length).toBeGreaterThan(0);
    expect(saved).toBeNull();
  });

  it("keeps the four messages byte-identical to the API's", () => {
    expect(MESSAGES.compositionRequired).toBe("Every track has a composition: choose how the melody, chords and structure were made.");
    expect(MESSAGES.lyricsNeedVocals).toBe("A track with lyrics has vocals: set Vocals, or set Lyrics to \"None in this track\".");
    expect(MESSAGES.instrumentsOrVocals).toBe("A track has instruments, vocals or both: they can't both be \"None in this track\".");
    expect(MESSAGES.aiOnly).toBe("SynthCrate only accepts music made with generative AI. Mark at least one part as made by AI.");
  });
});
