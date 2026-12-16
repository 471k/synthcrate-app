import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import authReducer from "@/features/auth/authSlice";
import { artistsApi, type ArtistResponse } from "../artistsApi";
import { filesApi } from "@/shared/api/filesApi";
import { socialApi } from "@/features/social/socialApi";
import type { Role } from "@/shared/types/roles";
import { ArtistDetailPage } from "../components/ArtistDetailPage";

// Owed by the extraction: the template's tests mixed this page with the deleted artist list. Since P2 an admin may
// manage any creator's profile and anyone else only their own (the server's OwnershipGuard answers 404 otherwise),
// so the page shows management controls on exactly those terms.
vi.mock("@/features/billing/useSubscriptionGuard", () => ({
  useSubscriptionGuard: () => ({ isReadOnly: false, cause: null, status: undefined }),
}));
const toastMock = vi.hoisted(() => ({ success: vi.fn(), error: vi.fn(), info: vi.fn() }));
vi.mock("sonner", () => ({ toast: toastMock }));

const ARTIST: ArtistResponse = {
  id: "a1", userId: "u-maria", firstName: "Maria", lastName: "Silva", email: "maria@example.com", isActive: true,
  avatarUrl: null, slug: "maria-silva", createdAt: "2026-11-01T10:00:00Z", updatedAt: "2026-11-02T10:00:00Z",
  bio: null, profileImageUrl: null, headerImageUrl: null,
};

let artistStatus = 200;
let lastPut: unknown = null;
const server = setupServer(
  http.get("http://localhost/api/v1/artists/a1", () =>
    artistStatus === 200 ? HttpResponse.json(ARTIST) : new HttpResponse(null, { status: artistStatus })),
  http.put("http://localhost/api/v1/artists/a1", async ({ request }) => {
    lastPut = await request.json();
    return HttpResponse.json({ ...ARTIST, ...(lastPut as object) });
  }),
  http.get("http://localhost/api/v1/artists/a1/social", () => HttpResponse.json([])),
);
beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); artistStatus = 200; lastPut = null; vi.clearAllMocks(); });
afterAll(() => server.close());

function Location() {
  const location = useLocation();
  return <div data-testid="location">{location.pathname + location.search}</div>;
}

function renderPage(role: Role, userId: string, path = "/artists/a1") {
  const store = configureStore({
    reducer: {
      auth: authReducer,
      [artistsApi.reducerPath]: artistsApi.reducer,
      [filesApi.reducerPath]: filesApi.reducer,
      [socialApi.reducerPath]: socialApi.reducer,
    },
    middleware: (gd) => gd().concat(artistsApi.middleware, filesApi.middleware, socialApi.middleware),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: { id: userId, email: "x@example.com" }, token: "t", role } as any,
    },
  });
  return render(
    <Provider store={store}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/artists/:id" element={<ArtistDetailPage />} />
          <Route path="/discover" element={<div>Discover</div>} />
        </Routes>
        <Location />
      </MemoryRouter>
    </Provider>,
  );
}

describe("ArtistDetailPage", () => {
  it("a creator on their own profile can edit it, and Save sends the changed fields", async () => {
    const user = userEvent.setup();
    renderPage("creator", "u-maria");
    expect(await screen.findByRole("heading", { level: 1, name: "Maria Silva" })).toBeInTheDocument();
    expect(screen.getByText("Creator")).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: /edit/i }));
    expect(screen.getByRole("heading", { name: "Edit profile" })).toBeInTheDocument();
    const firstName = screen.getByLabelText("First name");
    expect(firstName).toHaveValue("Maria");
    await user.clear(firstName);
    await user.type(firstName, "Mariana");
    await user.click(screen.getByRole("button", { name: /save changes/i }));

    await waitFor(() => expect(lastPut).toMatchObject({ firstName: "Mariana", lastName: "Silva", slug: "maria-silva" }));
    expect(toastMock.success).toHaveBeenCalledWith("Profile updated.");
  });

  it("marks the edit form's invalid fields aria-invalid, and leaves a valid one unmarked (D56, PD127)", async () => {
    const user = userEvent.setup();
    renderPage("creator", "u-maria");
    await screen.findByRole("heading", { level: 1, name: "Maria Silva" });
    await user.click(screen.getByRole("button", { name: /edit/i }));
    await user.clear(screen.getByLabelText("First name"));
    await user.clear(screen.getByLabelText("Last name"));
    const email = screen.getByLabelText("Email");
    await user.clear(email);
    await user.type(email, "maria@localhost");
    await user.click(screen.getByRole("button", { name: /save changes/i }));

    expect(await screen.findByText("First name is required")).toBeInTheDocument();
    expect(screen.getByLabelText("First name")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText("Last name")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText("Email")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByLabelText(/public profile slug/i)).toHaveAttribute("aria-invalid", "false");
    expect(lastPut).toBeNull();
  });

  it("another creator sees the profile without any management control", async () => {
    renderPage("creator", "u-someone-else");
    expect(await screen.findByRole("heading", { level: 1, name: "Maria Silva" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /edit/i })).not.toBeInTheDocument();
  });

  // The template let every studio owner (now the dormant label manager) manage every artist; the server refuses that.
  it("a label manager does not get controls for someone else's profile; an admin does", async () => {
    renderPage("label_manager", "u-label");
    expect(await screen.findByRole("heading", { level: 1, name: "Maria Silva" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /edit/i })).not.toBeInTheDocument();
    cleanup();

    renderPage("admin", "u-admin");
    expect(await screen.findByRole("heading", { level: 1, name: "Maria Silva" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /edit/i })).toBeInTheDocument();
  });

  it("has Profile and Social tabs, ?tab= picks one, and the removed ?tab=portfolio falls back to Profile (UX5)", async () => {
    renderPage("creator", "u-maria", "/artists/a1?tab=social");
    expect(await screen.findByRole("tab", { name: "Social" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("tab", { name: "Profile" })).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: "Portfolio" })).not.toBeInTheDocument();
    cleanup();
    renderPage("creator", "u-maria", "/artists/a1?tab=portfolio");
    expect(await screen.findByRole("tab", { name: "Profile" })).toHaveAttribute("aria-selected", "true");
  });

  it("a social-connect redirect toasts once, opens the Social tab and strips its one-shot parameters", async () => {
    renderPage("creator", "u-maria", "/artists/a1?social=connected&platform=TikTok");
    await waitFor(() => expect(toastMock.success).toHaveBeenCalledWith("TikTok connected successfully!"));
    await waitFor(() => expect(screen.getByTestId("location")).toHaveTextContent("/artists/a1?tab=social"));
  });

  // ── D16: bio (P2) and the image editors (P4) ────────────────────────────────

  it("the bio field counts characters, refuses more than 2,000, and Save sends the bio", async () => {
    const user = userEvent.setup();
    renderPage("creator", "u-maria");
    await screen.findByRole("heading", { level: 1, name: "Maria Silva" });
    await user.click(screen.getByRole("button", { name: /edit/i }));

    const bio = screen.getByLabelText("Bio");
    expect(bio).toHaveAttribute("aria-describedby", "bio-counter");
    expect(screen.getByText("0 / 2000")).toHaveAttribute("id", "bio-counter");
    await user.type(bio, "Modular{Enter}ambient");
    expect(screen.getByText("15 / 2000")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /save changes/i }));
    await waitFor(() => expect(lastPut).toMatchObject({ bio: "Modular\nambient" }));

    cleanup();
    lastPut = null;
    renderPage("creator", "u-maria");
    await screen.findByRole("heading", { level: 1, name: "Maria Silva" });
    await user.click(screen.getByRole("button", { name: /edit/i }));
    const longBio = screen.getByLabelText("Bio");
    await user.click(longBio);
    await user.paste("x".repeat(2001));
    expect(screen.getByText("2001 / 2000")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /save changes/i }));
    expect(await screen.findByText("Your bio can be up to 2,000 characters.")).toBeInTheDocument();
    expect(lastPut).toBeNull();
  });

  it("shows the bio with its line breaks, and the photo in the avatar", async () => {
    server.use(http.get("http://localhost/api/v1/artists/a1", () => HttpResponse.json({
      ...ARTIST, bio: "Line one\nLine two", profileImageUrl: "https://cdn.test/p.jpg",
    })));
    renderPage("creator", "u-maria");
    const bio = await screen.findByText(/Line one/);
    expect(bio).toHaveClass("whitespace-pre-line");
    expect(bio.textContent).toBe("Line one\nLine two");
    expect(screen.getByRole("img", { name: "Your profile photo" })).toHaveAttribute("src", "https://cdn.test/p.jpg");
  });

  it("the owner and an admin get the photo and header editors; another viewer does not", async () => {
    renderPage("creator", "u-maria");
    expect(await screen.findByRole("button", { name: "Upload photo" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Upload header" })).toBeInTheDocument();
    cleanup();

    renderPage("admin", "u-admin");
    expect(await screen.findByRole("button", { name: "Upload photo" })).toBeInTheDocument();
    cleanup();

    // Defence in depth: since D16 the server answers 404 to anyone but the owner or an admin (CP6).
    renderPage("creator", "u-someone-else");
    await screen.findByRole("heading", { level: 1, name: "Maria Silva" });
    expect(screen.queryByRole("button", { name: "Upload photo" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Upload header" })).not.toBeInTheDocument();
  });

  it("a profile that can't be found says so and leads back to Discover", async () => {
    artistStatus = 404;
    const user = userEvent.setup();
    renderPage("creator", "u-maria");
    expect(await screen.findByText("Creator not found.")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /back to discover/i }));
    expect(screen.getByTestId("location")).toHaveTextContent("/discover");
  });
});
