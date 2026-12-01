import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import authReducer from "@/features/auth/authSlice";
import { tracksApi } from "../tracksApi";
import { RecentlyDeletedPage } from "../components/RecentlyDeletedPage";

// D19 P3: the admin "Recently deleted" page (loading, empty, error, list, restore with confirmation).
const toastMock = vi.hoisted(() => ({ success: vi.fn(), error: vi.fn(), info: vi.fn() }));
vi.mock("sonner", () => ({ toast: toastMock }));

const API = "http://localhost/api/v1";
const ITEMS = [
  { id: "r1", type: "Release", title: "Night Drive EP", creatorName: "Ana Kola", deletedAt: "2026-11-30T10:00:00Z", daysLeft: 29, storagePurged: false, trackCount: 3 },
  { id: "t1", type: "Track", title: "Glass Rain", creatorName: "Ana Kola", deletedAt: "2026-11-29T10:00:00Z", daysLeft: 28, storagePurged: false, trackCount: 1 },
  { id: "t2", type: "Track", title: "Old Song", creatorName: "Ben", deletedAt: "2026-10-01T10:00:00Z", daysLeft: 0, storagePurged: true, trackCount: 1 },
];
let items = ITEMS;
let failList = false;
let restored: string[] = [];
let restoreStatus = 204;

const server = setupServer(
  http.get(`${API}/platform/catalog/deleted`, () => failList
    ? HttpResponse.json({ message: "boom" }, { status: 500 })
    : HttpResponse.json({ items, totalCount: items.length, page: 1, pageSize: 25, restoreDays: 30 })),
  http.post(`${API}/platform/catalog/:type/:id/restore`, ({ params }) => {
    if (restoreStatus !== 204) return HttpResponse.json({ message: "The audio for this track was already removed, so it can't be restored." }, { status: restoreStatus });
    restored.push(`${String(params.type)}/${String(params.id)}`);
    items = items.filter((i) => i.id !== params.id);
    return new HttpResponse(null, { status: 204 });
  }),
);
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); vi.clearAllMocks(); items = ITEMS; failList = false; restored = []; restoreStatus = 204; });
afterAll(() => server.close());

function renderPage() {
  const store = configureStore({
    reducer: { auth: authReducer, [tracksApi.reducerPath]: tracksApi.reducer },
    middleware: (gd) => gd().concat(tracksApi.middleware),
  });
  render(<Provider store={store}><RecentlyDeletedPage /></Provider>);
}

describe("RecentlyDeletedPage", () => {
  it("shows loading, then the deleted items with their type, days left and purged state", async () => {
    renderPage();
    expect(screen.getByText("Loading deleted items…")).toHaveAttribute("role", "status");
    const table = await screen.findByRole("table", { name: "Deleted tracks and releases, newest first" });
    const rows = within(table).getAllByRole("row").slice(1);
    expect(rows).toHaveLength(3);
    expect(rows[0]).toHaveTextContent("Night Drive EP");
    expect(rows[0]).toHaveTextContent("Release (3 tracks)");
    expect(rows[0]).toHaveTextContent("29");
    expect(rows[2]).toHaveTextContent("Audio removed");
    expect(within(rows[2]).getByRole("button", { name: "Restore Old Song" })).toBeDisabled();
  });

  it("shows the empty state", async () => {
    items = [];
    renderPage();
    expect(await screen.findByText("Nothing was deleted in the last 30 days.")).toBeInTheDocument();
  });

  it("shows an error with Try again", async () => {
    failList = true;
    renderPage();
    expect(await screen.findByRole("alert")).toHaveTextContent("The list could not be loaded.");
    failList = false;
    await userEvent.setup().click(screen.getByRole("button", { name: "Try again" }));
    expect(await screen.findByRole("table")).toBeInTheDocument();
  });

  it("asks before restoring; Cancel sends nothing, Restore restores the release and refreshes the list", async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByRole("table");

    await user.click(screen.getByRole("button", { name: "Restore Night Drive EP" }));
    const dialog = await screen.findByRole("alertdialog");
    expect(dialog).toHaveTextContent('Restore "Night Drive EP"?');
    expect(dialog).toHaveTextContent("the tracks deleted with it return");
    await user.click(within(dialog).getByRole("button", { name: "Cancel" }));
    expect(restored).toEqual([]);

    await user.click(screen.getByRole("button", { name: "Restore Night Drive EP" }));
    await user.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Restore" }));

    await waitFor(() => expect(restored).toEqual(["releases/r1"]));
    await waitFor(() => expect(screen.queryByText("Night Drive EP")).not.toBeInTheDocument());
    expect(toastMock.success).toHaveBeenCalledWith('"Night Drive EP" restored.');
  });

  it("shows the server's refusal", async () => {
    restoreStatus = 409;
    const user = userEvent.setup();
    renderPage();
    await screen.findByRole("table");

    await user.click(screen.getByRole("button", { name: "Restore Glass Rain" }));
    await user.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Restore" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("The audio for this track was already removed, so it can't be restored.");
  });
});
