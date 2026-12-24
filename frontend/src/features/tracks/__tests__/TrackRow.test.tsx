import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, cleanup, within, fireEvent, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Routes, Route, useLocation } from "react-router-dom";
import { toast } from "sonner";
import authReducer from "@/features/auth/authSlice";
import { moderationApi } from "@/features/moderation/moderationApi";
import { TrackList } from "@/features/tracks/components/catalog/TrackList";
import { TrackRow, type TrackRowTrack } from "@/features/tracks/components/catalog/TrackRow";
import { TrackRowSkeleton } from "@/features/tracks/components/catalog/TrackRowSkeleton";
import type { TrackColumn, TrackListVariant } from "@/features/tracks/components/catalog/trackListContext";
import { SITE_URL } from "@/shared/constants/legalEntity";

vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn() } }));

const FULL: TrackRowTrack = {
  id: "t1", title: "Night Drive", slug: "night-drive", creatorName: "Ana Kola", creatorSlug: "ana", generatorName: "Suno",
  coverUrl: null, durationMs: 245_000, publishedAt: "2026-11-27T10:00:00Z", genreName: "Synthwave", genreSlug: "synthwave",
  vocalsMode: "SyntheticVocals",
};

function LocationProbe() {
  return <div data-testid="path">{useLocation().pathname}</div>;
}

function renderRow(
  row: React.ReactElement,
  { variant = "table", columns }: { variant?: TrackListVariant; columns?: TrackColumn[] } = {},
) {
  const store = configureStore({
    reducer: { auth: authReducer, [moderationApi.reducerPath]: moderationApi.reducer },
    middleware: (gd) => gd().concat(moderationApi.middleware),
  });
  return render(
    <Provider store={store}>
      <MemoryRouter initialEntries={["/discover"]}>
        <Routes>
          <Route path="*" element={<><TrackList label="Tracks" variant={variant} columns={columns}>{row}</TrackList><LocationProbe /></>} />
        </Routes>
      </MemoryRouter>
    </Provider>,
  );
}

const originalShare = Object.getOwnPropertyDescriptor(navigator, "share");
beforeEach(() => vi.clearAllMocks());
afterEach(() => {
  cleanup();
  if (originalShare) Object.defineProperty(navigator, "share", originalShare);
  else delete (navigator as { share?: unknown }).share;
});

describe("TrackRow (D24 DP5)", () => {
  it("names the row link by the title alone and stretches it over the row", () => {
    renderRow(<TrackRow track={FULL} />);
    const link = screen.getByRole("link", { name: "Night Drive" });
    expect(link).toHaveAttribute("href", "/track/night-drive");
    expect(link.className).toContain("after:absolute");
    expect(link.className).toContain("after:inset-0");
    expect(link.closest("li")?.className).toContain("relative");
  });

  it("opens the track when the row's stretched link is clicked, and the creator when the creator link is", async () => {
    renderRow(<TrackRow track={FULL} />);
    fireEvent.click(screen.getByRole("link", { name: "Night Drive" }));
    expect(screen.getByTestId("path")).toHaveTextContent("/track/night-drive");
    cleanup();
    renderRow(<TrackRow track={FULL} />);
    await userEvent.click(screen.getByRole("link", { name: "Ana Kola" }));
    expect(screen.getByTestId("path")).toHaveTextContent("/artist/ana");
  });

  it("keeps the secondary controls above the stretched link, as separate tab stops in visual order", async () => {
    renderRow(<TrackRow track={FULL} />);
    const provenance = screen.getByRole("button", { name: "How Night Drive was made" });
    const creator = screen.getByRole("link", { name: "Ana Kola" });
    const genre = screen.getByRole("link", { name: "Synthwave" });
    const actions = screen.getByRole("button", { name: "More actions for Night Drive" });
    for (const el of [creator, genre, actions]) expect(el.className).toContain("z-10");
    expect(provenance.parentElement?.className).toContain("z-10");

    const user = userEvent.setup();
    await user.tab();
    expect(provenance).toHaveFocus();
    await user.tab();
    expect(screen.getByRole("link", { name: "Night Drive" })).toHaveFocus();
    await user.tab();
    expect(creator).toHaveFocus();
    await user.tab();
    expect(genre).toHaveFocus();
    await user.tab();
    expect(actions).toHaveFocus();
  });

  it("shows the table cells with screen-reader prefixes, and only the list's columns", () => {
    renderRow(<TrackRow track={FULL} />);
    const row = screen.getByRole("listitem");
    expect(row).toHaveTextContent("Genre: Synthwave");
    expect(row).toHaveTextContent("Released 27 Nov 2026");
    expect(row).toHaveTextContent("Length 4:05");
    cleanup();
    renderRow(<TrackRow track={FULL} />, { columns: ["length"] });
    expect(screen.getByRole("listitem")).not.toHaveTextContent("Genre:");
    expect(screen.getByRole("listitem")).not.toHaveTextContent("Released");
    expect(screen.getByRole("listitem")).toHaveTextContent("Length 4:05");
  });

  it("renders no columns in a compact row", () => {
    renderRow(<TrackRow track={FULL} />, { variant: "compact" });
    expect(screen.getByRole("listitem")).not.toHaveTextContent("Length 4:05");
    expect(screen.queryByTestId("track-list-header")).not.toBeInTheDocument();
  });

  // D48 DA1: a column the list shows never leaves a blank cell under its header.
  it("marks a missing genre, date or length with a dash for the eye and 'not set' for screen readers", () => {
    renderRow(<TrackRow track={{ ...FULL, genreName: null, genreSlug: null, durationMs: null, publishedAt: null }} />);
    const row = screen.getByRole("listitem");
    expect(screen.queryByRole("link", { name: "Synthwave" })).not.toBeInTheDocument();
    for (const label of ["Genre", "Released", "Length"]) {
      const words = within(row).getByText(`${label}: not set`);
      expect(words).toHaveClass("sr-only");
      const dash = words.previousElementSibling;
      expect(dash).toHaveTextContent(/^—$/);
      expect(dash).toHaveAttribute("aria-hidden", "true");
      // The cell keeps its column's width, so the row still lines up with the header.
      expect(words.parentElement?.className).toContain("tabular-nums");
    }
    expect(within(row).getByText("Length: not set").parentElement).toHaveClass("w-12", "text-right");
  });

  it("leaves present values as they were, with no dash, and marks only the columns the list shows", () => {
    renderRow(<TrackRow track={FULL} />);
    expect(screen.getByRole("listitem")).not.toHaveTextContent("—");
    expect(screen.getByRole("listitem")).not.toHaveTextContent("not set");
    cleanup();
    renderRow(<TrackRow track={{ id: "t9", title: "Bare", slug: "bare", generatorName: null }} />, { columns: ["length"] });
    const row = screen.getByRole("listitem");
    expect(row).toHaveTextContent("Length: not set");
    expect(row).not.toHaveTextContent("Genre: not set");
    expect(row).not.toHaveTextContent("Released: not set");
    cleanup();
    renderRow(<TrackRow track={{ ...FULL, durationMs: null }} />, { variant: "compact" });
    expect(screen.getByRole("listitem")).not.toHaveTextContent("not set");
  });

  it("supports leading content, and hiding the cover and the creator", () => {
    renderRow(<TrackRow track={FULL} leading={<span data-testid="rank">7</span>} showCover={false} showCreator={false} />);
    expect(screen.getByTestId("rank")).toHaveTextContent("7");
    expect(screen.queryByTestId("cover-placeholder")).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Ana Kola" })).not.toBeInTheDocument();
    cleanup();
    renderRow(<TrackRow track={FULL} />);
    expect(screen.getByTestId("cover-placeholder")).toBeInTheDocument();
  });

  it("uses the catalog type scale: a 16 px semibold title over a 12 px creator line (DP10)", () => {
    renderRow(<TrackRow track={FULL} />);
    expect(screen.getByRole("link", { name: "Night Drive" }).className).toMatch(/text-base font-semibold/);
    expect(screen.getByRole("link", { name: "Ana Kola" }).parentElement?.className).toContain("text-xs");
  });
});

describe("TrackRow AI tag (D48 PD90, DA2)", () => {
  it("shows 'Fully AI' or 'AI-assisted' after the title, on the title's line, in table and compact rows", () => {
    for (const [value, text] of [["FullyAi", "Fully AI"], ["AiAssisted", "AI-assisted"]] as const) {
      for (const variant of ["table", "compact"] as const) {
        renderRow(<TrackRow track={{ ...FULL, aiClassification: value }} />, { variant });
        const tag = screen.getByTestId("row-ai-tag");
        expect(tag, `${value} ${variant}`).toHaveTextContent(new RegExp(`^${text}$`));
        const link = screen.getByRole("link", { name: "Night Drive" });
        expect(tag.previousElementSibling).toBe(link);
        expect(tag.parentElement).toHaveClass("flex", "min-w-0", "items-center");
        cleanup();
      }
    }
  });

  it("is absent when the classification is null or missing", () => {
    renderRow(<TrackRow track={{ ...FULL, aiClassification: null }} />);
    expect(screen.queryByTestId("row-ai-tag")).not.toBeInTheDocument();
    cleanup();
    renderRow(<TrackRow track={FULL} />);
    expect(screen.queryByTestId("row-ai-tag")).not.toBeInTheDocument();
    expect(screen.getByRole("listitem")).not.toHaveTextContent(/Fully AI|AI-assisted/);
  });

  it("stays out of the row link's name, and lets the title truncate first", () => {
    renderRow(<TrackRow track={{ ...FULL, aiClassification: "FullyAi" }} />);
    const link = screen.getByRole("link", { name: "Night Drive" });
    expect(link).toHaveTextContent(/^Night Drive$/);
    expect(link).toHaveClass("min-w-0", "truncate", "after:absolute", "after:inset-0");
    const tag = screen.getByTestId("row-ai-tag");
    expect(tag).toHaveClass("shrink-0", "whitespace-nowrap", "rounded-full", "border", "text-xs", "text-muted-foreground");
    // D48-C2: it yields when the text column is too narrow to hold it and a readable title (visibility classes last).
    expect(tag.className).toMatch(/ hidden @\[9\.5rem\]:block$/);
    expect(link.closest(".\\@container")).toHaveClass("min-w-0", "flex-1");
    // Plain text under the stretched link: not a control, no tab stop, and no z-index that would lift it over the link.
    expect(tag.tagName).toBe("SPAN");
    expect(tag).not.toHaveAttribute("tabindex");
    expect(tag.className).not.toMatch(/\bz-/);
  });

  it("keeps the provenance button, which still opens with the same label first", async () => {
    renderRow(<TrackRow track={{ ...FULL, aiClassification: "AiAssisted" }} />);
    await userEvent.click(screen.getByRole("button", { name: "How Night Drive was made" }));
    const panel = screen.getByRole("group", { name: "How this track was made" });
    expect(within(panel).getAllByText(/./, { selector: "p" })[0]).toHaveTextContent("AI-assisted");
    expect(screen.getByTestId("row-ai-tag")).toHaveTextContent("AI-assisted");
  });
});

describe("TrackList header (D26 DP13)", () => {
  function renderList(headerStart?: React.ReactNode) {
    const store = configureStore({
      reducer: { auth: authReducer, [moderationApi.reducerPath]: moderationApi.reducer },
      middleware: (gd) => gd().concat(moderationApi.middleware),
    });
    return render(
      <Provider store={store}>
        <MemoryRouter>
          <TrackList label="Tracks" variant="table" headerStart={headerStart}><TrackRow track={FULL} /></TrackList>
        </MemoryRouter>
      </Provider>,
    );
  }

  it("shows Title and the column labels, all hidden from screen readers, without headerStart", () => {
    renderList();
    const header = screen.getByTestId("track-list-header");
    expect(header).not.toHaveAttribute("aria-hidden");
    const cells = Array.from(header.children);
    expect(cells.map((c) => c.textContent)).toEqual(["Title", "Parts", "Genre", "Released", "Length", ""]);
    for (const c of cells) expect(c).toHaveAttribute("aria-hidden", "true");
  });

  it("puts headerStart in place of Title, readable by screen readers, and keeps the labels hidden", () => {
    renderList(<p>24 tracks</p>);
    const header = screen.getByTestId("track-list-header");
    expect(within(header).queryByText("Title")).not.toBeInTheDocument();
    const count = within(header).getByText("24 tracks");
    expect(count.closest("[aria-hidden]")).toBeNull();
    for (const label of ["Genre", "Released", "Length"]) {
      expect(within(header).getByText(label)).toHaveAttribute("aria-hidden", "true");
    }
  });
});

describe("RowProvenance's visible name (D62, WCAG 1.4.13)", () => {
  const NAME = "How Night Drive was made";
  const button = () => screen.getByRole("button", { name: NAME });
  const label = () => screen.queryByTestId("row-provenance-name");

  it("shows the button's own words while a mouse points at it, or at the label, and hides them when it leaves", async () => {
    renderRow(<TrackRow track={FULL} />);
    const user = userEvent.setup();
    expect(label()).not.toBeInTheDocument();
    await user.hover(button());
    expect(label()).toHaveTextContent(NAME);
    expect(label()).toHaveAttribute("aria-hidden", "true");
    expect(button()).not.toHaveAttribute("title");
    // user-event leaves out `relatedTarget`, which browsers set and React reads, so this crossing is sent by hand.
    fireEvent.pointerOut(button(), { relatedTarget: label() });
    expect(label()).toBeInTheDocument();
    fireEvent.pointerOut(label()!, { relatedTarget: screen.getByRole("link", { name: "Night Drive" }) });
    expect(label()).not.toBeInTheDocument();
  });

  it("shows them on keyboard focus and hides them on blur", async () => {
    renderRow(<TrackRow track={FULL} />);
    const user = userEvent.setup();
    while (document.activeElement !== button()) await user.tab();
    expect(label()).toHaveTextContent(NAME);
    await user.tab();
    expect(label()).not.toBeInTheDocument();
  });

  it("hides them on Escape, from a mouse or from the keyboard, and leaves the focus where it was", async () => {
    renderRow(<TrackRow track={FULL} />);
    const user = userEvent.setup();
    await user.hover(button());
    await user.keyboard("{Escape}");
    expect(label()).not.toBeInTheDocument();
    while (document.activeElement !== button()) await user.tab();
    expect(label()).toBeInTheDocument();
    await user.keyboard("{Escape}");
    expect(label()).not.toBeInTheDocument();
    expect(button()).toHaveFocus();
  });

  it("is absent while the panel is open, and on touch", async () => {
    renderRow(<TrackRow track={FULL} />);
    const user = userEvent.setup();
    await user.hover(button());
    await user.click(button());
    expect(screen.getByRole("group", { name: "How this track was made" })).toBeInTheDocument();
    expect(label()).not.toBeInTheDocument();
    cleanup();
    renderRow(<TrackRow track={FULL} />);
    fireEvent.pointerEnter(button(), { pointerType: "touch" });
    expect(label()).not.toBeInTheDocument();
  });
});

describe("TrackList's column headers (PD157)", () => {
  it("are plain labels: nothing to press, no sort state, normal weight", () => {
    renderRow(<TrackRow track={FULL} />);
    const header = screen.getByTestId("track-list-header");
    expect(within(header).queryAllByRole("button", { hidden: true })).toEqual([]);
    expect(within(header).queryAllByRole("link", { hidden: true })).toEqual([]);
    expect(header.querySelector("[aria-sort], [tabindex], svg")).toBeNull();
    expect(header).toHaveClass("font-normal", "cursor-default");
    for (const cell of Array.from(header.children)) expect(cell.className).not.toMatch(/hover:|cursor-pointer|font-(medium|semibold|bold)/);
  });
});

describe("RowProvenance (D24 DP6)", () => {
  it("opens on click with the generator, vocals, the source and a link; closes on a second click", async () => {
    renderRow(<TrackRow track={FULL} />);
    const user = userEvent.setup();
    const button = screen.getByRole("button", { name: "How Night Drive was made" });
    expect(button).toHaveAttribute("aria-expanded", "false");
    await user.click(button);
    const panel = screen.getByRole("group", { name: "How this track was made" });
    expect(button).toHaveAttribute("aria-expanded", "true");
    expect(button).toHaveAttribute("aria-controls", panel.id);
    expect(within(panel).getByText("Made with Suno")).toBeInTheDocument();
    expect(within(panel).getByText("AI-generated vocals")).toBeInTheDocument();
    expect(within(panel).getByText("Declared by the creator")).toBeInTheDocument();
    expect(within(panel).getByRole("link", { name: "How this track was made" })).toHaveAttribute("href", "/track/night-drive");
    await user.click(button);
    expect(screen.queryByRole("group", { name: "How this track was made" })).not.toBeInTheDocument();
  });

  it("closes on Escape and returns focus to the button; Tab moves into the link", async () => {
    renderRow(<TrackRow track={FULL} />);
    const user = userEvent.setup();
    const button = screen.getByRole("button", { name: "How Night Drive was made" });
    await user.click(button);
    await user.tab();
    expect(screen.getByRole("link", { name: "How this track was made" })).toHaveFocus();
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("group")).not.toBeInTheDocument();
    expect(button).toHaveFocus();
  });

  it("closes on an outside click and returns focus to the button", async () => {
    renderRow(<TrackRow track={FULL} />);
    const user = userEvent.setup();
    const button = screen.getByRole("button", { name: "How Night Drive was made" });
    await user.click(button);
    fireEvent.mouseDown(document.body);
    expect(screen.queryByRole("group")).not.toBeInTheDocument();
    await waitFor(() => expect(button).toHaveFocus());
  });

  it("starts with the AI label when known (D37 AI2), and leaves it out when null", async () => {
    renderRow(<TrackRow track={{ ...FULL, aiClassification: "FullyAi" }} />);
    await userEvent.click(screen.getByRole("button", { name: "How Night Drive was made" }));
    const lines = within(screen.getByRole("group", { name: "How this track was made" })).getAllByText(/./, { selector: "p" });
    expect(lines[0]).toHaveTextContent("Fully AI");
    expect(lines[1]).toHaveTextContent("Made with Suno");
    cleanup();
    renderRow(<TrackRow track={{ ...FULL, aiClassification: "AiAssisted" }} />);
    await userEvent.click(screen.getByRole("button", { name: "How Night Drive was made" }));
    expect(within(screen.getByRole("group", { name: "How this track was made" })).getByText("AI-assisted")).toBeInTheDocument();
    cleanup();
    renderRow(<TrackRow track={{ ...FULL, aiClassification: null }} />);
    await userEvent.click(screen.getByRole("button", { name: "How Night Drive was made" }));
    expect(screen.queryByText("Fully AI")).not.toBeInTheDocument();
    expect(screen.queryByText("AI-assisted")).not.toBeInTheDocument();
  });

  it("leaves out the vocals line without a vocals mode, and renders nothing without a generator", async () => {
    renderRow(<TrackRow track={{ ...FULL, vocalsMode: null }} />);
    await userEvent.click(screen.getByRole("button", { name: "How Night Drive was made" }));
    expect(screen.queryByText("AI-generated vocals")).not.toBeInTheDocument();
    cleanup();
    renderRow(<TrackRow track={{ ...FULL, generatorName: null }} />);
    expect(screen.queryByRole("button", { name: "How Night Drive was made" })).not.toBeInTheDocument();
  });
});

describe("TrackRowActions (D24 DP7)", () => {
  it("offers Copy link and Report, and no Share where the browser can't share", async () => {
    delete (navigator as { share?: unknown }).share;
    renderRow(<TrackRow track={FULL} />);
    await userEvent.click(screen.getByRole("button", { name: "More actions for Night Drive" }));
    expect(await screen.findByRole("menuitem", { name: "Copy link" })).toBeInTheDocument();
    expect(screen.getByRole("menuitem", { name: "Report…" })).toBeInTheDocument();
    expect(screen.queryByRole("menuitem", { name: "Share…" })).not.toBeInTheDocument();
    expect(screen.queryByRole("menuitem", { name: /play|queue|buy/i })).not.toBeInTheDocument();
  });

  it("shares the track's absolute link where the browser can, and ignores a cancelled share", async () => {
    const share = vi.fn().mockRejectedValue(new DOMException("cancelled", "AbortError"));
    Object.defineProperty(navigator, "share", { value: share, configurable: true });
    renderRow(<TrackRow track={FULL} />);
    await userEvent.click(screen.getByRole("button", { name: "More actions for Night Drive" }));
    await userEvent.click(await screen.findByRole("menuitem", { name: "Share…" }));
    expect(share).toHaveBeenCalledWith({ title: "Night Drive", url: `${SITE_URL}/track/night-drive` });
    expect(toast.error).not.toHaveBeenCalled();
  });

  it("copies the absolute track URL and says so, or says it couldn't", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, "clipboard", { value: { writeText }, configurable: true });
    renderRow(<TrackRow track={FULL} />);
    await userEvent.click(screen.getByRole("button", { name: "More actions for Night Drive" }));
    await userEvent.click(await screen.findByRole("menuitem", { name: "Copy link" }));
    expect(writeText).toHaveBeenCalledWith(`${SITE_URL}/track/night-drive`);
    await waitFor(() => expect(toast.success).toHaveBeenCalledWith("Link copied"));

    writeText.mockRejectedValueOnce(new Error("denied"));
    await userEvent.click(screen.getByRole("button", { name: "More actions for Night Drive" }));
    await userEvent.click(await screen.findByRole("menuitem", { name: "Copy link" }));
    await waitFor(() => expect(toast.error).toHaveBeenCalledWith("Couldn't copy the link"));
  });

  it("opens the report dialog for the track, and returns focus to the menu button when it closes", async () => {
    renderRow(<TrackRow track={FULL} />);
    const user = userEvent.setup();
    const trigger = screen.getByRole("button", { name: "More actions for Night Drive" });
    await user.click(trigger);
    await user.click(await screen.findByRole("menuitem", { name: "Report…" }));
    const dialog = await screen.findByRole("dialog", { name: "Report “Night Drive”" });
    await user.click(within(dialog).getByRole("button", { name: "Cancel" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    await waitFor(() => expect(trigger).toHaveFocus());
  });

  it("starts a compact row's menu with the genre, date and length", async () => {
    renderRow(<TrackRow track={FULL} />, { variant: "compact" });
    await userEvent.click(screen.getByRole("button", { name: "More actions for Night Drive" }));
    const menu = await screen.findByRole("menu");
    expect(menu).toHaveTextContent("Genre: Synthwave");
    expect(menu).toHaveTextContent("Released 27 Nov 2026");
    expect(menu).toHaveTextContent("Length 4:05");
  });
});

describe("TrackRowSkeleton (D24 DP11)", () => {
  it("is one status with hidden blocks, at the row's height", () => {
    render(<TrackRowSkeleton rows={3} />);
    const status = screen.getByRole("status", { name: "Loading tracks" });
    expect(status).toHaveTextContent(/loading tracks/i);
    const rows = screen.getAllByTestId("track-row-skeleton-row");
    expect(rows).toHaveLength(3);
    for (const row of rows) expect(row.className).toContain("min-h-14");
    expect(rows[0].parentElement).toHaveAttribute("aria-hidden", "true");
  });
});

describe("TrackRow five lines (D58 PD131)", () => {
  const MIXED_ROW: TrackRowTrack = { ...FULL, partOrigins: "AHSNH" };

  it("draws the strip in the parts column and under the creator line when partOrigins parses", () => {
    renderRow(<TrackRow track={MIXED_ROW} />);
    const row = screen.getByRole("listitem");
    const strips = within(row).getAllByTestId("provenance-lines");
    expect(strips).toHaveLength(2);
    // The column's strip: pitch 8, five lanes (40 px) by 96 px, in a w-24 cell.
    const cell = within(row).getByTestId("row-parts-cell");
    expect(cell).toHaveClass("w-24");
    expect(within(cell).getByTestId("provenance-lines")).toHaveAttribute("viewBox", "0 0 96 40");
    // The stacked strip under the creator: pitch 7, 35 px, full width; hidden from page-lg where the column draws it.
    const stacked = strips.find((s) => !cell.contains(s))!;
    expect(stacked).toHaveAttribute("viewBox", "0 0 160 35");
    expect(stacked).toHaveClass("h-[35px]", "w-full", "page-lg:hidden");
    expect(stacked.previousElementSibling).toHaveTextContent("Ana Kola");
  });

  it("keeps the stacked strip at every width in a compact row, and in a table list without the parts column", () => {
    renderRow(<TrackRow track={MIXED_ROW} />, { variant: "compact" });
    let strips = within(screen.getByRole("listitem")).getAllByTestId("provenance-lines");
    expect(strips).toHaveLength(1);
    expect(strips[0]).not.toHaveClass("page-lg:hidden");
    cleanup();
    renderRow(<TrackRow track={MIXED_ROW} />, { columns: ["length"] });
    strips = within(screen.getByRole("listitem")).getAllByTestId("provenance-lines");
    expect(strips).toHaveLength(1);
    expect(strips[0]).not.toHaveClass("page-lg:hidden");
    expect(screen.queryByTestId("row-parts-cell")).not.toBeInTheDocument();
  });

  it("draws no strip and no placeholder when partOrigins is null, missing or malformed", () => {
    for (const partOrigins of [null, undefined, "AAH", "XXXXX"]) {
      cleanup();
      renderRow(<TrackRow track={{ ...FULL, partOrigins }} />);
      const row = screen.getByRole("listitem");
      expect(within(row).queryByTestId("provenance-lines")).not.toBeInTheDocument();
      // The column keeps its width so the row lines up with the header, and says nothing (D58: no placeholder).
      expect(within(row).getByTestId("row-parts-cell")).toBeEmptyDOMElement();
    }
  });

  it("hides the strips from screen readers, so nothing is read twice, and leaves the row link's name alone", () => {
    renderRow(<TrackRow track={MIXED_ROW} />);
    for (const strip of screen.getAllByTestId("provenance-lines")) {
      expect(strip).toHaveAttribute("aria-hidden", "true");
      expect(strip).toHaveAttribute("focusable", "false");
      expect(strip.textContent).toBe("");
    }
    expect(screen.getByRole("link", { name: "Night Drive" })).toBeInTheDocument();
  });

  it("lists the five parts in the provenance panel, with the track page's labels", async () => {
    const user = userEvent.setup();
    renderRow(<TrackRow track={{ ...MIXED_ROW, aiClassification: "AiAssisted" }} />);
    await user.click(screen.getByRole("button", { name: "How Night Drive was made" }));
    const panel = screen.getByRole("group", { name: "How this track was made" });
    const parts = within(panel).getByTestId("row-provenance-parts");
    expect(Array.from(parts.querySelectorAll("dt")).map((d) => d.textContent))
      .toEqual(["Composition", "Lyrics", "Vocals", "Instruments", "Mixing and mastering"]);
    expect(Array.from(parts.querySelectorAll("dd")).map((d) => d.textContent))
      .toEqual(["Made by AI", "Made by a person", "AI-assisted", "None", "Made by a person"]);
    // Under the classification.
    expect(parts.previousElementSibling).toHaveTextContent("AI-assisted");
  });

  it("leaves the panel's parts list out when partOrigins doesn't parse", async () => {
    const user = userEvent.setup();
    renderRow(<TrackRow track={{ ...FULL, partOrigins: "AAH" }} />);
    await user.click(screen.getByRole("button", { name: "How Night Drive was made" }));
    expect(screen.queryByTestId("row-provenance-parts")).not.toBeInTheDocument();
  });

  it("shows Parts first in the table header", () => {
    renderRow(<TrackRow track={MIXED_ROW} />);
    const cells = Array.from(screen.getByTestId("track-list-header").children);
    expect(cells.map((c) => c.textContent)).toEqual(["Title", "Parts", "Genre", "Released", "Length", ""]);
  });
});

describe("TrackRowSkeleton five lines (D58)", () => {
  it("reserves the strip under the creator in both variants, and the parts column in a table from page-lg", () => {
    render(<TrackRowSkeleton rows={1} />);
    let strip = screen.getByTestId("track-row-skeleton-strip");
    expect(strip).toHaveClass("mt-1", "h-[35px]", "w-full", "page-lg:hidden");
    // The text column's lines take the real row's heights: the 24 px title line and the 16 px creator line.
    expect(strip.parentElement?.children[0]).toHaveClass("h-6");
    expect(strip.parentElement?.children[1]).toHaveClass("h-4");
    const row = screen.getByTestId("track-row-skeleton-row");
    expect(row.querySelector(".w-24.h-10")).not.toBeNull();
    cleanup();
    render(<TrackRowSkeleton rows={1} variant="compact" />);
    strip = screen.getByTestId("track-row-skeleton-strip");
    expect(strip).toHaveClass("h-[35px]", "w-full");
    expect(strip).not.toHaveClass("page-lg:hidden");
    cleanup();
    render(<TrackRowSkeleton rows={1} columns={["length"]} />);
    expect(screen.getByTestId("track-row-skeleton-strip")).not.toHaveClass("page-lg:hidden");
  });

  it("matches the real row's strip classes, so the list doesn't shift when the tracks arrive", () => {
    render(<TrackRowSkeleton rows={1} />);
    const skeletonStrip = screen.getByTestId("track-row-skeleton-strip");
    cleanup();
    renderRow(<TrackRow track={{ ...FULL, partOrigins: "AAAAH" }} />);
    const stacked = screen.getAllByTestId("provenance-lines").find((s) => !screen.getByTestId("row-parts-cell").contains(s))!;
    for (const cls of ["mt-1", "h-[35px]", "w-full", "page-lg:hidden"]) {
      expect(stacked).toHaveClass(cls);
      expect(skeletonStrip).toHaveClass(cls);
    }
  });
});

describe("TrackRow on a plate (D64)", () => {
  const PLATE: TrackRowTrack = { ...FULL, partOrigins: "AHSNH", aiClassification: "AiAssisted", hasPreview: true };

  it("draws the track's lines on the provenance button: the same name and panel, no icon", async () => {
    renderRow(<TrackRow track={PLATE} />, { variant: "plate" });
    const button = screen.getByRole("button", { name: "How Night Drive was made" });
    expect(within(button).getByTestId("provenance-lines")).toHaveAttribute("aria-hidden", "true");
    expect(button.querySelector(".lucide-sparkles")).toBeNull();
    // Once: not under the creator line too.
    expect(screen.getAllByTestId("provenance-lines")).toHaveLength(1);
    await userEvent.click(button);
    const panel = screen.getByRole("group", { name: "How this track was made" });
    expect(panel).toHaveTextContent("Made with Suno");
    expect(within(panel).getByTestId("row-provenance-parts")).toHaveTextContent("LyricsMade by a person");
  });

  it("keeps the icon when the lines can't be drawn, so the button is never empty", () => {
    renderRow(<TrackRow track={{ ...PLATE, partOrigins: null }} />, { variant: "plate" });
    expect(screen.getByRole("button", { name: "How Night Drive was made" }).querySelector(".lucide-sparkles")).not.toBeNull();
  });

  it("has a round play key at the end, not over the cover, and nothing there without a preview", () => {
    renderRow(<TrackRow track={PLATE} />, { variant: "plate" });
    const play = screen.getByRole("button", { name: "Play Night Drive by Ana Kola" });
    expect(play.className).toContain("rounded-full");
    expect(play.className).not.toContain("opacity-0");
    cleanup();
    renderRow(<TrackRow track={{ ...PLATE, hasPreview: false }} />, { variant: "plate" });
    expect(screen.queryByRole("button", { name: /^Play/ })).not.toBeInTheDocument();
  });

  it("says how the track was made first in its menu, for the widths where the button has no room", async () => {
    renderRow(<TrackRow track={PLATE} />, { variant: "plate" });
    await userEvent.click(screen.getByRole("button", { name: "More actions for Night Drive" }));
    const menu = screen.getByRole("menu");
    const lines = [...menu.querySelectorAll("span.block")].map((el) => [el.textContent, el.className.includes("page-md:hidden")]);
    expect(lines).toEqual([
      ["AI-assisted", true], ["Made with Suno", true],
      ["Genre: Synthwave", false], ["Released 27 Nov 2026", false], ["Length 4:05", false],
    ]);
  });

  it("leaves the other lists' menus as they were", async () => {
    renderRow(<TrackRow track={PLATE} />, { variant: "compact" });
    await userEvent.click(screen.getByRole("button", { name: "More actions for Night Drive" }));
    expect(screen.getByRole("menu")).not.toHaveTextContent("Made with");
  });

  it("loads at the plate's own height, laid out like the list", () => {
    render(<TrackRowSkeleton rows={2} variant="plate" leading listClassName="page-lg:grid" />);
    const rows = screen.getAllByTestId("track-row-skeleton-row");
    expect(rows).toHaveLength(2);
    expect(rows[0].className).toContain("min-h-16");
    expect(rows[0].parentElement?.className).toContain("page-lg:grid");
    expect(screen.queryByTestId("track-row-skeleton-strip")).not.toBeInTheDocument();
  });
});
