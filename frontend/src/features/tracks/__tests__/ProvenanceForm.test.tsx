import { describe, it, expect, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { ProvenanceForm } from "@/features/tracks/components/ProvenanceForm";
import type { CreatorTrackProvenance, SaveTrackProvenanceRequest } from "@/features/tracks/tracks.types";

const API = "http://localhost/api/v1";
const GENERATORS = [
  { id: "g-suno", name: "Suno", slug: "suno", isOther: false },
  { id: "g-other", name: "Other", slug: "other", isOther: true },
];
const EMPTY: CreatorTrackProvenance = {
  trackId: "t1",
  provenance: null,
  currentAttestation: { version: 0, text: "[PLACEHOLDER: Legal wording pending] I confirm this track does not impersonate a real artist.", isPlaceholder: true, effectiveFrom: "2026-11-27T00:00:00Z" },
  attestationIsCurrent: false,
};

let saved: SaveTrackProvenanceRequest | null = null;
const server = setupServer(
  http.get(`${API}/creator/tracks/t1/provenance`, () => HttpResponse.json(EMPTY)),
  http.get(`${API}/ai-generators`, () => HttpResponse.json(GENERATORS)),
  http.put(`${API}/creator/tracks/t1/provenance`, async ({ request }) => {
    saved = (await request.json()) as SaveTrackProvenanceRequest;
    return HttpResponse.json({ ...EMPTY, attestationIsCurrent: true });
  }),
);

beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); saved = null; });
afterAll(() => server.close());

function renderForm() {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  render(<Provider store={store}><ProvenanceForm trackId="t1" /></Provider>);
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

  it("lists every missing field and saves nothing", async () => {
    const user = userEvent.setup();
    renderForm();
    await user.click(await screen.findByRole("button", { name: /save provenance/i }));
    expect(await screen.findAllByText(/choose the ai generator/i)).not.toHaveLength(0);
    expect(screen.getAllByText(/accept the attestation to save/i)).not.toHaveLength(0);
    expect(saved).toBeNull();
  });

  it("requires a tool name for Other", async () => {
    const user = userEvent.setup();
    renderForm();
    await user.selectOptions(await screen.findByLabelText("AI generator"), "g-other");
    await user.type(screen.getByLabelText("Version"), "1");
    await user.click(screen.getByRole("checkbox", { name: /impersonate/i }));
    await user.click(screen.getByRole("button", { name: /save provenance/i }));
    expect(await screen.findAllByText(/enter the name of the tool/i)).not.toHaveLength(0);
    expect(saved).toBeNull();
  });

  it("saves with the attestation ticked from the keyboard and announces it", async () => {
    const user = userEvent.setup();
    renderForm();
    await user.selectOptions(await screen.findByLabelText("AI generator"), "g-suno");
    await user.type(screen.getByLabelText("Version"), "v5");
    await user.click(screen.getByRole("checkbox", { name: /edited/i }));
    const attest = screen.getByRole("checkbox", { name: /impersonate/i });
    attest.focus();
    await user.keyboard(" ");
    expect(attest).toBeChecked();
    await user.click(screen.getByRole("button", { name: /save provenance/i }));

    await waitFor(() => expect(saved).not.toBeNull());
    expect(saved).toMatchObject({ generatorId: "g-suno", generatorVersion: "v5", humanEditing: ["Edited"], attestationVersion: 0, attested: true, otherGeneratorName: null });
    expect(await screen.findByText("AI provenance saved.")).toBeInTheDocument();
  });

  it("shows the server's message when saving fails", async () => {
    server.use(http.put(`${API}/creator/tracks/t1/provenance`, () =>
      HttpResponse.json({ status: 422, message: "The attestation wording has changed." }, { status: 422 })));
    const user = userEvent.setup();
    renderForm();
    await user.selectOptions(await screen.findByLabelText("AI generator"), "g-suno");
    await user.type(screen.getByLabelText("Version"), "v5");
    await user.click(screen.getByRole("checkbox", { name: /impersonate/i }));
    await user.click(screen.getByRole("button", { name: /save provenance/i }));
    expect(await screen.findByRole("alert")).toHaveTextContent("The attestation wording has changed.");
  });
});
