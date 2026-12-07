import { afterAll, afterEach, beforeAll, describe, expect, it, vi } from "vitest";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { configureStore } from "@reduxjs/toolkit";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "@/features/tracks/tracksApi";
import { GenresAdminPage } from "@/features/tracks/components/GenresAdminPage";
import { genreNameError, genreSlugPreview } from "@/features/tracks/genreSlug";
import type { AdminGenre } from "@/features/tracks/tracks.types";

// D50 P4: the admin's genre list. Families with their sub-genres under them, both alphabetical; add a genre, add a
// sub-genre, rename, deactivate (after a confirmation that says tracks keep it) and reactivate. The dialog shows the
// slug a new genre will get; the server decides, and its messages (409 duplicate, 422) show in the dialog.
vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn(), info: vi.fn() } }));

const API = "http://localhost/api/v1";

function genre(id: string, name: string, slug: string, parentGenreId: string | null = null, extra: Partial<AdminGenre> = {}): AdminGenre {
  return { id, name, slug, parentGenreId, isActive: true, trackCount: 0, visibleTrackCount: 0, ...extra };
}
const SEED: AdminGenre[] = [
  genre("g-techno", "Techno", "techno", null, { trackCount: 4, visibleTrackCount: 3 }),
  genre("sg-tech", "Tech House", "house-tech-house", "g-house"),
  genre("g-house", "House", "house", null, { trackCount: 12, visibleTrackCount: 9 }),
  genre("sg-deep", "Deep House", "house-deep-house", "g-house", { trackCount: 5, visibleTrackCount: 2 }),
  genre("g-dub", "Dubstep", "dubstep", null, { isActive: false }),
];

let genres: AdminGenre[] = [];
let posts: unknown[] = [];
let puts: { id: string; body: unknown }[] = [];

const server = setupServer(
  http.get(`${API}/platform/genres`, () => HttpResponse.json(genres)),
  http.post(`${API}/platform/genres`, async ({ request }) => {
    const body = (await request.json()) as { name: string; parentGenreId: string | null };
    posts.push(body);
    const family = genres.find((g) => g.id === body.parentGenreId) ?? null;
    const own = body.name.toLowerCase().replace(/[^a-z0-9]+/g, "-");
    const created = genre(`new-${posts.length}`, body.name, family ? `${family.slug}-${own}` : own, body.parentGenreId);
    genres = [...genres, created];
    return HttpResponse.json(created, { status: 201 });
  }),
  http.put(`${API}/platform/genres/:id`, async ({ request, params }) => {
    const body = (await request.json()) as { name: string; isActive: boolean };
    puts.push({ id: String(params.id), body });
    genres = genres.map((g) => (g.id === params.id ? { ...g, name: body.name, isActive: body.isActive } : g));
    return HttpResponse.json(genres.find((g) => g.id === params.id));
  }),
);
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); genres = []; posts = []; puts = []; });
afterAll(() => server.close());

function renderPage(seed: AdminGenre[] = SEED) {
  genres = seed.map((g) => ({ ...g }));
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (getDefault) => getDefault().concat(tracksApi.middleware),
  });
  return render(
    <Provider store={store}>
      <MemoryRouter><GenresAdminPage /></MemoryRouter>
    </Provider>,
  );
}

/** The table row whose header cell holds `name`. */
async function rowOf(name: string) {
  const header = await screen.findByRole("rowheader", { name: new RegExp(`(^|: )${name}$`) });
  return header.closest("tr") as HTMLElement;
}
const cells = (row: HTMLElement) => within(row).getAllByRole("cell").map((c) => c.textContent);

describe("Genres admin page: the list", () => {
  it("lists each genre followed by its sub-genres, both alphabetical, with slug, status as text and the two counts", async () => {
    renderPage();
    await screen.findByRole("rowheader", { name: "House" });
    const names = screen.getAllByRole("rowheader").map((h) => h.textContent);
    expect(names).toEqual(["Dubstep", "House", "Sub-genre of House: Deep House", "Sub-genre of House: Tech House", "Techno"]);
    expect(screen.getAllByRole("columnheader").map((h) => h.textContent)).toEqual(["Name", "Slug", "Status", "Tracks", "Visible tracks", "Actions"]);

    expect(cells(await rowOf("House")).slice(0, 4)).toEqual(["house", "Active", "12", "9"]);
    expect(cells(await rowOf("Deep House")).slice(0, 4)).toEqual(["house-deep-house", "Active", "5", "2"]);
    expect(cells(await rowOf("Dubstep")).slice(0, 4)).toEqual(["dubstep", "Inactive", "0", "0"]);
  });

  it("offers Add sub-genre on genres only, and names every row action after its genre", async () => {
    renderPage();
    const house = await rowOf("House");
    expect(within(house).getByRole("button", { name: "Add sub-genre to House" })).toHaveTextContent("Add sub-genre");
    expect(within(house).getByRole("button", { name: "Rename House" })).toHaveTextContent("Rename");
    expect(within(house).getByRole("button", { name: "Deactivate House" })).toHaveTextContent("Deactivate");
    const deep = await rowOf("Deep House");
    expect(within(deep).queryByRole("button", { name: /Add sub-genre/ })).not.toBeInTheDocument();
    expect(within(deep).getByRole("button", { name: "Rename Deep House" })).toBeInTheDocument();
    expect(within(await rowOf("Dubstep")).getByRole("button", { name: "Reactivate Dubstep" })).toBeInTheDocument();
    for (const button of within(house).getAllByRole("button")) expect(button.className).toContain("min-h-11");
  });

  it("shows a loading line, then an empty state when there is no genre", async () => {
    renderPage([]);
    expect(screen.getByText("Loading genres…")).toHaveAttribute("role", "status");
    expect(await screen.findByText("No genres")).toBeInTheDocument();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Add genre" })).toBeEnabled();
  });

  it("says when the list could not be loaded, and loads it on Try again", async () => {
    server.use(http.get(`${API}/platform/genres`, () => HttpResponse.json({ message: "nope" }, { status: 500 }), { once: true }));
    const user = userEvent.setup();
    renderPage();
    expect(await screen.findByRole("alert")).toHaveTextContent("The genres could not be loaded.");
    await user.click(screen.getByRole("button", { name: "Try again" }));
    expect(await screen.findByRole("rowheader", { name: "House" })).toBeInTheDocument();
    expect(screen.queryByText("The genres could not be loaded.")).not.toBeInTheDocument();
  });
});

describe("Genres admin page: adding", () => {
  it("adds a genre: the dialog shows the slug it will get, and the list reloads", async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByRole("rowheader", { name: "House" });
    const add = screen.getByRole("button", { name: "Add genre" });
    await user.click(add);
    const dialog = await screen.findByRole("dialog", { name: "Add genre" });
    const name = within(dialog).getByLabelText("Name");
    expect(name).toHaveFocus();
    expect(dialog).toHaveTextContent("The slug is made from the name and can't be changed later.");
    await user.type(name, "Drum & Bass");
    expect(dialog).toHaveTextContent("Slug: drum-and-bass. It can't be changed later.");
    expect(name).toHaveAccessibleDescription(/Slug: drum-and-bass/);
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(posts).toEqual([{ name: "Drum & Bass", parentGenreId: null }]);
    expect(await screen.findByRole("rowheader", { name: "Drum & Bass" })).toBeInTheDocument();
    expect(screen.getByText("Drum & Bass added.")).toBeInTheDocument();
    await waitFor(() => expect(add).toHaveFocus());
  });

  it("adds a sub-genre under its genre: the slug starts with the genre's", async () => {
    const user = userEvent.setup();
    renderPage();
    const opener = within(await rowOf("House")).getByRole("button", { name: "Add sub-genre to House" });
    await user.click(opener);
    const dialog = await screen.findByRole("dialog", { name: "Add sub-genre to House" });
    await user.type(within(dialog).getByLabelText("Name"), "  Acid House ");
    expect(dialog).toHaveTextContent("Slug: house-acid-house.");
    await user.click(within(dialog).getByRole("button", { name: "Add" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(posts).toEqual([{ name: "Acid House", parentGenreId: "g-house" }]);
    expect(await screen.findByRole("rowheader", { name: "Sub-genre of House: Acid House" })).toBeInTheDocument();
    expect(screen.getByText("Acid House added to House.")).toBeInTheDocument();
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it("shows the slug with a number when the plain one is taken", async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByRole("rowheader", { name: "House" });
    await user.click(screen.getByRole("button", { name: "Add genre" }));
    const dialog = await screen.findByRole("dialog");
    await user.type(within(dialog).getByLabelText("Name"), "Techno!");
    expect(dialog).toHaveTextContent("Slug: techno-2.");
  });

  it("refuses an empty name and a name with no letters or numbers before calling the server", async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByRole("rowheader", { name: "House" });
    await user.click(screen.getByRole("button", { name: "Add genre" }));
    const dialog = await screen.findByRole("dialog");
    const name = within(dialog).getByLabelText("Name");
    await user.click(within(dialog).getByRole("button", { name: "Add" }));
    expect(within(dialog).getByRole("alert")).toHaveTextContent("Give the genre a name.");
    expect(name).toHaveAttribute("aria-invalid", "true");
    expect(name).toHaveAccessibleDescription(/Give the genre a name\./);

    await user.type(name, "!!!");
    expect(within(dialog).queryByRole("alert")).not.toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Add" }));
    expect(within(dialog).getByRole("alert")).toHaveTextContent("Give the genre a name with letters or numbers in it.");
    expect(posts).toEqual([]);
    expect(name).toHaveAttribute("maxlength", "100");
  });

  it("shows the server's message for a duplicate name and keeps the dialog open", async () => {
    server.use(http.post(`${API}/platform/genres`, () => HttpResponse.json({ message: "There is already a genre called \"house\"." }, { status: 409 })));
    const user = userEvent.setup();
    renderPage();
    await screen.findByRole("rowheader", { name: "House" });
    await user.click(screen.getByRole("button", { name: "Add genre" }));
    const dialog = await screen.findByRole("dialog");
    await user.type(within(dialog).getByLabelText("Name"), "house");
    await user.click(within(dialog).getByRole("button", { name: "Add" }));
    expect(await within(dialog).findByRole("alert")).toHaveTextContent("There is already a genre called \"house\".");
    expect(screen.getByRole("dialog")).toBeInTheDocument();
  });

  it("Cancel closes the dialog without saving and returns focus to the button that opened it", async () => {
    const user = userEvent.setup();
    renderPage();
    const opener = within(await rowOf("Techno")).getByRole("button", { name: "Add sub-genre to Techno" });
    await user.click(opener);
    const dialog = await screen.findByRole("dialog");
    await user.type(within(dialog).getByLabelText("Name"), "Hard Techno");
    await user.click(within(dialog).getByRole("button", { name: "Cancel" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(posts).toEqual([]);
    await waitFor(() => expect(opener).toHaveFocus());
  });
});

describe("Genres admin page: renaming", () => {
  it("renames a genre, keeps its slug and its status, and says the slug stays", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(within(await rowOf("Deep House")).getByRole("button", { name: "Rename Deep House" }));
    const dialog = await screen.findByRole("dialog", { name: "Rename Deep House" });
    const name = within(dialog).getByLabelText("Name");
    expect(name).toHaveValue("Deep House");
    expect(dialog).toHaveTextContent("The slug stays house-deep-house, so links to it keep working.");
    await user.clear(name);
    await user.type(name, "Deep");
    await user.click(within(dialog).getByRole("button", { name: "Save name" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(puts).toEqual([{ id: "sg-deep", body: { name: "Deep", isActive: true } }]);
    const renamed = await rowOf("Deep");
    expect(cells(renamed)[0]).toBe("house-deep-house");
    expect(screen.getByText("Deep House is now called Deep.")).toBeInTheDocument();
  });

  it("renaming an inactive genre leaves it inactive", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(within(await rowOf("Dubstep")).getByRole("button", { name: "Rename Dubstep" }));
    const dialog = await screen.findByRole("dialog");
    await user.type(within(dialog).getByLabelText("Name"), " / Riddim");
    await user.click(within(dialog).getByRole("button", { name: "Save name" }));
    await waitFor(() => expect(puts).toEqual([{ id: "g-dub", body: { name: "Dubstep / Riddim", isActive: false } }]));
  });
});

describe("Genres admin page: deactivating and reactivating", () => {
  it("asks before deactivating a genre, saying tracks keep it, and does nothing on Keep it", async () => {
    const user = userEvent.setup();
    renderPage();
    const opener = within(await rowOf("House")).getByRole("button", { name: "Deactivate House" });
    await user.click(opener);
    const dialog = await screen.findByRole("alertdialog", { name: "Deactivate House?" });
    expect(dialog).toHaveTextContent("Creators can no longer choose it, or its sub-genres, for a track. Tracks that already have it keep it, and its page stays. You can reactivate it later.");
    await user.click(within(dialog).getByRole("button", { name: "Keep it" }));
    await waitFor(() => expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument());
    expect(puts).toEqual([]);
    await waitFor(() => expect(opener).toHaveFocus());
  });

  it("deactivates a sub-genre after the confirmation: the row says Inactive and offers Reactivate", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(within(await rowOf("Deep House")).getByRole("button", { name: "Deactivate Deep House" }));
    const dialog = await screen.findByRole("alertdialog", { name: "Deactivate Deep House?" });
    expect(dialog).toHaveTextContent("Creators can no longer choose it for a track. Tracks that already have it keep it. You can reactivate it later.");
    await user.click(within(dialog).getByRole("button", { name: "Deactivate" }));

    await waitFor(() => expect(puts).toEqual([{ id: "sg-deep", body: { name: "Deep House", isActive: false } }]));
    const row = await rowOf("Deep House");
    await waitFor(() => expect(cells(row)[1]).toBe("Inactive"));
    expect(screen.getByText("Deep House is no longer offered.")).toBeInTheDocument();
    const reactivate = await within(row).findByRole("button", { name: "Reactivate Deep House" });
    await waitFor(() => expect(reactivate).toHaveFocus());
  });

  it("reactivates without a confirmation", async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(within(await rowOf("Dubstep")).getByRole("button", { name: "Reactivate Dubstep" }));
    await waitFor(() => expect(puts).toEqual([{ id: "g-dub", body: { name: "Dubstep", isActive: true } }]));
    expect(screen.queryByRole("alertdialog")).not.toBeInTheDocument();
    await waitFor(async () => expect(cells(await rowOf("Dubstep"))[1]).toBe("Active"));
    expect(screen.getByText("Dubstep is offered again.")).toBeInTheDocument();
  });

  it("shows the server's message when the change is refused", async () => {
    server.use(http.put(`${API}/platform/genres/:id`, () => HttpResponse.json({ message: "The genre could not be changed right now." }, { status: 409 })));
    const user = userEvent.setup();
    renderPage();
    await user.click(within(await rowOf("Dubstep")).getByRole("button", { name: "Reactivate Dubstep" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("The genre could not be changed right now.");
    expect(cells(await rowOf("Dubstep"))[1]).toBe("Inactive");
  });
});

describe("genreSlug: the slug preview mirrors the server's rule", () => {
  const none = new Set<string>();
  it.each([
    ["House", null, "house"],
    ["Drum & Bass", null, "drum-and-bass"],
    ["  Raw / Deep / Hypnotic ", "techno", "techno-raw-deep-hypnotic"],
    ["Électro Café", null, "electro-cafe"],
    ["UK Garage (2-Step)", null, "uk-garage-2-step"],
  ])("%s under %s gives %s", (name, family, expected) => {
    expect(genreSlugPreview(name, family, none)).toBe(expected);
  });

  it("gives nothing while the name has no letter or digit", () => {
    expect(genreSlugPreview("", null, none)).toBeNull();
    expect(genreSlugPreview(" &!? ", null, none)).toBe("and");
    expect(genreSlugPreview("!?", "house", none)).toBeNull();
  });

  it("adds -2, -3 when the slug is taken, and keeps within 80 characters", () => {
    expect(genreSlugPreview("House", null, new Set(["house"]))).toBe("house-2");
    expect(genreSlugPreview("House", null, new Set(["house", "house-2"]))).toBe("house-3");
    const long = "a".repeat(100);
    expect(genreSlugPreview(long, null, none)).toHaveLength(80);
    const second = genreSlugPreview(long, null, new Set(["a".repeat(80)]))!;
    expect(second).toHaveLength(80);
    expect(second.endsWith("-2")).toBe(true);
    expect(genreSlugPreview(long, "house", none)).toHaveLength(80);
  });

  it("names the problem with a name in the server's words", () => {
    expect(genreNameError("  ")).toBe("Give the genre a name.");
    expect(genreNameError("!!!")).toBe("Give the genre a name with letters or numbers in it.");
    expect(genreNameError("x".repeat(101))).toBe("A genre name can have at most 100 characters.");
    expect(genreNameError("Deep House")).toBeNull();
  });
});
