import { describe, it, expect, vi, beforeAll, afterEach, afterAll } from "vitest";
import { render, screen, cleanup, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { configureStore } from "@reduxjs/toolkit";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";
import authReducer from "@/features/auth/authSlice";
import { socialApi, type SocialLinkStatus, type SocialPlatform } from "@/features/social/socialApi";
import { ArtistSocialTab } from "../components/ArtistSocialTab";

// Owed by the extraction: the template's tests were built around the Instagram sync panel, removed with it. The tab
// is now one list of four verification-only platforms under one loading / error / read-only treatment.
vi.mock("@/features/billing/useSubscriptionGuard", () => ({
  useSubscriptionGuard: () => ({ isReadOnly: false, cause: null, status: undefined }),
}));
vi.mock("sonner", () => ({ toast: { success: vi.fn(), error: vi.fn(), info: vi.fn() } }));

const ARTIST_ID = "a1";
const link = (platform: SocialPlatform, over: Partial<SocialLinkStatus> = {}): SocialLinkStatus => ({
  platform, handle: null, isVerified: false, verifiedAt: null, verificationMethod: null,
  isOAuthConfigured: true, isManualCheckSupported: true, hasPendingCode: false, pendingCodeExpiresAt: null, ...over,
});
const LINKS = [link("TikTok", { handle: "maria", isVerified: true, verificationMethod: "OAuthConnect" }), link("Facebook"), link("X"), link("YouTube")];

let linksStatus = 200;
let linksCalls = 0;
const server = setupServer(
  http.get(`http://localhost/api/v1/artists/${ARTIST_ID}/social`, () => {
    linksCalls++;
    return linksStatus === 200 ? HttpResponse.json(LINKS) : new HttpResponse(null, { status: linksStatus });
  }),
);
beforeAll(() => server.listen({ onUnhandledRequest: "error" }));
afterEach(() => { server.resetHandlers(); cleanup(); linksStatus = 200; linksCalls = 0; });
afterAll(() => server.close());

function renderTab(props: { canManage?: boolean; isOwnProfile?: boolean; slug?: string | null } = {}) {
  const store = configureStore({
    reducer: { auth: authReducer, [socialApi.reducerPath]: socialApi.reducer },
    middleware: (gd) => gd().concat(socialApi.middleware),
    preloadedState: {
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      auth: { user: { id: "u1", email: "m@x.com" }, token: "t", role: "creator" } as any,
    },
  });
  return render(
    <Provider store={store}>
      <ArtistSocialTab
        artistId={ARTIST_ID} firstName="Maria" slug={props.slug ?? "maria-silva"}
        canManage={props.canManage ?? false} isOwnProfile={props.isOwnProfile ?? true}
      />
    </Provider>,
  );
}

describe("ArtistSocialTab", () => {
  it("says it is loading until the links arrive", () => {
    renderTab();
    expect(screen.getByLabelText("Loading connected accounts")).toHaveAttribute("aria-busy", "true");
  });

  it("on your own profile lists the four platforms, no Instagram, and links your public page", async () => {
    renderTab({ isOwnProfile: true });
    const list = await screen.findByRole("list", { name: "Connected accounts" });
    for (const name of ["TikTok", "Facebook", "X", "YouTube"]) {
      expect(within(list).getByText(name, { exact: true })).toBeInTheDocument();
    }
    expect(within(list).queryByText(/instagram/i)).not.toBeInTheDocument();
    expect(screen.getByText(/link your accounts so people can find you/i)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /view public profile/i }).getAttribute("href")).toMatch(/\/artist\/maria-silva$/);
  });

  it("an admin managing someone else's profile is told whose accounts they are", async () => {
    renderTab({ canManage: true, isOwnProfile: false });
    expect(await screen.findByText(/link maria's accounts so people can find them/i)).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /view public profile/i })).not.toBeInTheDocument();
  });

  it("anyone else sees the accounts read-only, with the reason", async () => {
    renderTab({ canManage: false, isOwnProfile: false });
    expect(await screen.findByText("Only this creator manages the connections on their profile.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /connect/i })).not.toBeInTheDocument();
  });

  it("a failed load says so and Try again asks again", async () => {
    linksStatus = 500;
    const user = userEvent.setup();
    renderTab({ isOwnProfile: true });
    expect(await screen.findByText("We couldn't load your connected accounts.")).toBeInTheDocument();
    const before = linksCalls;
    await user.click(screen.getByRole("button", { name: "Try again" }));
    await vi.waitFor(() => expect(linksCalls).toBeGreaterThan(before));
  });
});
