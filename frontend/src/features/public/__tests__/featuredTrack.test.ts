import { describe, it, expect } from "vitest";
import { featuredWhenSettled, pickFeaturedTrack, type FeaturedSource } from "@/features/public/featuredTrack";
import type { ChartEntry } from "@/features/plays/plays.types";
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";
import { titleSizeClass } from "@/shared/utils/displayTitle";

const track = (id: string) => ({ id, title: id, slug: id }) as PublicCatalogTrack;
const entry = (rank: number, id: string): ChartEntry => ({ rank, previousRank: null, track: track(id) });
const waiting = <T,>(): FeaturedSource<T> => ({ settled: false, items: [] });
const answered = <T,>(...items: T[]): FeaturedSource<T> => ({ settled: true, items });

describe("pickFeaturedTrack (PD159)", () => {
  it("takes the entry ranked 1, wherever it is in the list", () => {
    expect(pickFeaturedTrack([entry(3, "c"), entry(1, "a"), entry(2, "b")], [entry(1, "p")], [track("n")]))
      .toEqual({ kind: "number-one", track: track("a") });
  });

  it("without a No. 1 (taken down) goes to the staff picks, never to rank 2", () => {
    expect(pickFeaturedTrack([entry(2, "b"), entry(3, "c")], [entry(1, "p"), entry(2, "q")], [track("n")]))
      .toEqual({ kind: "staff-pick", track: track("p") });
  });

  it("takes the first staff pick, whatever its rank says", () => {
    expect(pickFeaturedTrack([], [entry(4, "p"), entry(1, "q")], [track("n")])).toEqual({ kind: "staff-pick", track: track("p") });
  });

  it("then the newest track, then nothing", () => {
    expect(pickFeaturedTrack([entry(2, "b")], [], [track("n"), track("m")])).toEqual({ kind: "newest", track: track("n") });
    expect(pickFeaturedTrack([entry(2, "b")], [], [])).toBeNull();
    expect(pickFeaturedTrack([], [], [])).toBeNull();
  });
});

describe("featuredWhenSettled: no choice while a better source may still answer", () => {
  it("waits for the Top 100, even when the others have answered", () => {
    expect(featuredWhenSettled(waiting(), answered(entry(1, "p")), answered(track("n")))).toBeUndefined();
  });

  it("chooses the No. 1 at once, without waiting for the rest", () => {
    expect(featuredWhenSettled(answered(entry(1, "a")), waiting(), waiting())).toEqual({ kind: "number-one", track: track("a") });
  });

  it("without a No. 1 waits for the staff picks, then for the new tracks", () => {
    expect(featuredWhenSettled(answered(entry(2, "b")), waiting(), answered(track("n")))).toBeUndefined();
    expect(featuredWhenSettled(answered(), answered(entry(1, "p")), waiting())).toEqual({ kind: "staff-pick", track: track("p") });
    expect(featuredWhenSettled(answered(), answered(), waiting())).toBeUndefined();
    expect(featuredWhenSettled(answered(), answered(), answered(track("n")))).toEqual({ kind: "newest", track: track("n") });
  });

  it("answers null once everything has settled and nothing was found", () => {
    expect(featuredWhenSettled(answered(), answered(), answered())).toBeNull();
  });
});

describe("titleSizeClass (D64)", () => {
  it("steps down once over 28 characters and twice over 60", () => {
    const sizes = [28, 29, 60, 61].map((n) => titleSizeClass("x".repeat(n), "home"));
    expect(sizes[0]).toContain("page-lg:text-[5.25rem]");
    expect(sizes[1]).toContain("page-lg:text-[4rem]");
    expect(sizes[2]).toBe(sizes[1]);
    expect(sizes[3]).toContain("page-lg:text-[3rem]");
    expect(titleSizeClass("Night Drive", "track")).toBe("text-[2.5rem] page-lg:text-[4rem]");
  });
});
