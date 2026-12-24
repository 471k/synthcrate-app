import { describe, it, expect, afterEach } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter } from "react-router-dom";
import authReducer from "@/features/auth/authSlice";
import playerReducer from "@/features/player/playerSlice";
import { TrackCrate, TrackCrateSkeleton } from "@/features/public/components/TrackCrate";
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";

const track = (id: string, title: string, extra: Partial<PublicCatalogTrack> = {}): PublicCatalogTrack => ({
  id, title, slug: id, creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno", coverUrl: null, durationMs: 200_000,
  publishedAt: null, genreName: null, genreSlug: null, vocalsMode: null, aiClassification: "FullyAi", hasPreview: true, ...extra,
});
const TRACKS = [
  track("t1", "Night Drive"),
  track("t2", "Glass Rain", { hasPreview: false, creatorSlug: null, aiClassification: null }),
  track("t3", "Low Tide", { aiClassification: "AiAssisted" }),
];

afterEach(() => cleanup());

function renderCrate() {
  const store = configureStore({ reducer: { auth: authReducer, player: playerReducer } });
  render(<Provider store={store}><MemoryRouter><TrackCrate label="New tracks" tracks={TRACKS} /></MemoryRouter></Provider>);
  const items = within(screen.getByRole("list", { name: "New tracks" })).getAllByRole("listitem");
  return { store, items };
}

describe("TrackCrate (D64)", () => {
  it("each item links to its track and its creator, and says how the track was made", () => {
    const { items } = renderCrate();
    expect(items).toHaveLength(3);
    expect(within(items[0]).getByRole("link", { name: "Night Drive" })).toHaveAttribute("href", "/track/t1");
    expect(within(items[0]).getByRole("link", { name: "Ana Kola" })).toHaveAttribute("href", "/artist/ana");
    expect(within(items[0]).getByText("Fully AI")).toBeInTheDocument();
    expect(within(items[2]).getByText("AI-assisted")).toBeInTheDocument();
    // No creator page: plain text. No classification: no label, and never a guess.
    expect(within(items[1]).getAllByRole("link")).toHaveLength(1);
    expect(within(items[1]).getByText("Ana Kola")).toBeInTheDocument();
    expect(within(items[1]).queryByText(/AI/)).not.toBeInTheDocument();
  });

  it("plays from an item with the crate as the queue, skipping tracks without a preview", async () => {
    const { store, items } = renderCrate();
    expect(within(items[1]).queryByRole("button")).not.toBeInTheDocument();
    await userEvent.click(within(items[2]).getByRole("button", { name: "Play Low Tide by Ana Kola" }));
    const player = store.getState().player;
    expect(player.queue.map((t) => t.id)).toEqual(["t1", "t3"]);
    expect(player.index).toBe(1);
  });

  it("hides the disc behind the cover from assistive technology", () => {
    const { items } = renderCrate();
    expect(items[0].querySelector(".record-disc")).toHaveAttribute("aria-hidden", "true");
  });

  it("loads as a status with the same boxes", () => {
    render(<TrackCrateSkeleton label="Loading New tracks" />);
    expect(screen.getByRole("status", { name: "Loading New tracks" })).toBeInTheDocument();
  });
});
