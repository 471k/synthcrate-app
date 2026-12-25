import { useEffect, useState } from "react";
import type { ComponentType, ReactNode } from "react";
import { Navigate, Outlet, ScrollRestoration, createBrowserRouter, useLocation, useNavigate } from "react-router-dom";
import type { Location, RouteObject } from "react-router-dom";
import type { NotFoundPage } from "@/features/public/components/NotFoundPage";
import { ErrorBoundary } from "@/shared/components/ErrorBoundary";
import { ClientLayout } from "@/layouts/ClientLayout";
import { ArtistLayout } from "@/layouts/ArtistLayout";
import { OwnerLayout } from "@/layouts/OwnerLayout";
import { AdminLayout } from "@/layouts/AdminLayout";
import { Role } from "@/shared/types/roles";
import { FEATURES } from "@/shared/config/features";
import { logout } from "@/features/auth/authSlice";
import { clearSessionExpired } from "@/features/ui/uiSlice";
import { PlayerHost } from "@/features/player/components/PlayerHost";
import { useAppDispatch, useAppSelector } from "./hooks";
import { PUBLIC_PAGE_LOADERS } from "./publicPageLoaders";
import { useHoldRestoredScroll } from "./useHoldRestoredScroll";

// The login page, told where to come back to (LoginPage honours ?redirect= after sign-in), so a
// link from an email or a bookmark still opens its page once the person has signed in.
export function loginPathFor(location: Pick<Location, "pathname" | "search">, reason?: string): string {
  const params = new URLSearchParams();
  if (reason) params.set("reason", reason);
  const target = location.pathname + location.search;
  if (location.pathname !== "/" && !location.pathname.startsWith("/login")) params.set("redirect", target);
  const query = params.toString();
  return query ? `/login?${query}` : "/login";
}

/**
 * To the sign-in page, saying so when the session ran out or was ended from another device (D68). Decided once: AppRoot
 * clears the flag while the sign-in page is still loading, and a second answer would drop the reason from the address.
 */
function SignInRedirect() {
  const location = useLocation();
  const sessionExpired = useAppSelector((s) => s.ui.sessionExpired);
  const [to] = useState(() => loginPathFor(location, sessionExpired ? "session_expired" : undefined));
  return <Navigate to={to} replace />;
}

export function RoleGuard({ allowedRoles }: { allowedRoles: Role[] }) {
  const role = useAppSelector((s) => s.auth.role);

  if (!role) return <SignInRedirect />;
  if (!allowedRoles.includes(role)) return <Navigate to={getRoleRedirectPath(role)} replace />;

  return <Outlet />;
}

// The home each role lands on.
export function getRoleRedirectPath(role: Role): string {
  switch (role) {
    // Interim homes after the extraction (2026-11-25): the template's were the client's bookings, the
    // artist's Today page and the owner dashboard, all removed with the tattoo domain. The risk-areas
    // run gives listeners and creators real homes.
    case Role.Listener: return "/discover";
    case Role.Creator: return "/artists/me";
    case Role.LabelManager: return "/artists/me";
    case Role.Admin: return "/platform";
  }
}

// PW1 (D43): every page is its own chunk, fetched the first time its route matches, so a visitor downloads the
// pages they open instead of the whole app. Pages are imported from their own files, not the feature barrels, so
// a chunk holds one page (and what only it uses). The layouts, guards, AppRoot and the providers stay in the entry
// chunk. `page` keeps the ErrorBoundary the signed-in pages had; `publicPage` adds none, as before.
type LazyPage = () => Promise<{ element: ReactNode }>;
function page(load: () => Promise<ComponentType>): LazyPage {
  return async () => {
    const Page = await load();
    return { element: <ErrorBoundary><Page /></ErrorBoundary> };
  };
}
function publicPage(load: () => Promise<ComponentType>): LazyPage {
  return async () => {
    const Page = await load();
    return { element: <Page /> };
  };
}

// Shown while the first route's chunk loads on a full page load (a deep link, a reload), so that moment is never
// a blank page. In-app navigations keep the current page on screen until the next one is ready.
export function RouteHydrateFallback() {
  return (
    <main className="min-h-screen p-4">
      <p className="text-sm text-muted-foreground" role="status">Loading…</p>
    </main>
  );
}

function IndexRedirect({ home }: { home: ReactNode }) {
  const role = useAppSelector((s) => s.auth.role);
  // A signed-out visit to / gets the catalog front page (UX2, 2026-11-28): charts, new tracks and genres.
  // Signed-in users still go to their role home (a listener lands on /discover, where the tour mounts).
  if (!role) return home;
  return <Navigate to={getRoleRedirectPath(role)} replace />;
}

// Any URL no route matches gets a real "Page not found" instead of a silent redirect, so a broken
// link is visible and the user chooses where to go next.
function NotFoundRoute({ Page }: { Page: typeof NotFoundPage }) {
  const role = useAppSelector((s) => s.auth.role);
  if (!role) return <Page homePath="/" homeLabel="Go to the home page" showDiscover />;
  return <Page homePath={getRoleRedirectPath(role)} homeLabel="Back to SynthCrate" />;
}

export function AppRoot() {
  const dispatch = useAppDispatch();
  const navigate = useNavigate();
  const location = useLocation();
  const sessionExpired = useAppSelector((s) => s.ui.sessionExpired);

  useEffect(() => {
    if (sessionExpired) {
      dispatch(clearSessionExpired());
      dispatch(logout());
      navigate(loginPathFor(location, "session_expired"), { replace: true });
    }
  }, [sessionExpired, location, dispatch, navigate]);


  return (
    <>
      <Outlet />
    </>
  );
}

function AppLayout() {
  const role = useAppSelector((s) => s.auth.role);
  switch (role) {
    case Role.LabelManager:  return <OwnerLayout />;
    case Role.Creator: return <ArtistLayout />;
    case Role.Listener: return <ClientLayout />;
    case Role.Admin: return <AdminLayout />;
    default:          return <Outlet />;
  }
}

export const routes: RouteObject[] = [
  { path: "/login",           lazy: publicPage(() => import("@/features/auth/components/LoginPage").then((m) => m.LoginPage)) },
  { path: "/forgot-password", lazy: publicPage(() => import("@/features/auth/components/ForgotPasswordPage").then((m) => m.ForgotPasswordPage)) },
  { path: "/reset-password",  lazy: publicPage(() => import("@/features/auth/components/ResetPasswordPage").then((m) => m.ResetPasswordPage)) },
  { path: "/verify-email",    lazy: publicPage(() => import("@/features/auth/components/VerifyEmailPage").then((m) => m.VerifyEmailPage)) },
  { path: "/confirm-change-email", lazy: publicPage(() => import("@/features/auth/components/ConfirmChangeEmailPage").then((m) => m.ConfirmChangeEmailPage)) },
  // The template's /register was studio registration (removed with the studios feature in the
  // extraction, 2026-11-25); /register is listener sign-up and /creator-register creator sign-up.
  { path: "/register",        lazy: publicPage(() => import("@/features/auth/components/ClientRegisterPage").then((m) => m.ClientRegisterPage)) },
  { path: "/client-register", element: <Navigate to="/register" replace /> },
  // Direct creator sign-up (P2, Phi 2026-11-25).
  { path: "/creator-register", lazy: publicPage(() => import("@/features/auth/components/CreatorRegisterPage").then((m) => m.CreatorRegisterPage)) },
  { path: "/discover",        lazy: publicPage(() => PUBLIC_PAGE_LOADERS.discover().then((m) => m.DiscoverPage)) },
  // D53 (PD85): catalog search; noindex,follow from the page's meta, never in the sitemap.
  { path: "/search",          lazy: publicPage(() => import("@/features/public/components/SearchPage").then((m) => m.SearchPage)) },
  { path: "/artist/:slug",            lazy: publicPage(() => PUBLIC_PAGE_LOADERS.creator().then((m) => m.PublicCreatorPage)) },
  { path: "/track/:slug",             lazy: publicPage(() => PUBLIC_PAGE_LOADERS.track().then((m) => m.PublicTrackPage)) },
  { path: "/release/:slug",           lazy: publicPage(() => PUBLIC_PAGE_LOADERS.catalog().then((m) => m.PublicReleasePage)) },
  { path: "/genre/:slug",             lazy: publicPage(() => PUBLIC_PAGE_LOADERS.catalog().then((m) => m.GenrePage)) },
  { path: "/charts",                  element: <Navigate to="/charts/top-100" replace /> },
  { path: "/charts/:type",            lazy: publicPage(() => PUBLIC_PAGE_LOADERS.charts().then((m) => m.ChartPage)) },

  // ── Public policy / legal surfaces ───────────────────────────────────────────
  { path: "/privacy",         lazy: publicPage(() => import("@/features/public/components/PrivacyPolicyPage").then((m) => m.PrivacyPolicyPage)) },
  { path: "/terms",           lazy: publicPage(() => import("@/features/public/components/TermsOfServicePage").then((m) => m.TermsOfServicePage)) },
  { path: "/contact",         lazy: publicPage(() => import("@/features/public/components/ContactPage").then((m) => m.ContactPage)) },
  // UX9 (2026-11-28): the tattoo-era Features and FAQ pages were deleted; old links go home. nginx answers them
  // with a 301 first (nginx.conf.template), so this redirect only covers in-app navigation and `pnpm dev`.
  { path: "/features",        element: <Navigate to="/" replace /> },
  { path: "/faq",             element: <Navigate to="/" replace /> },
  // Pricing and the refund policy describe the dormant Billing module, so they are routed only while its switch is
  // on, like /platform/subscriptions (no nginx rule: the switch is build-time and a 301 would outlive it).
  FEATURES.billing
    ? { path: "/pricing", lazy: publicPage(() => import("@/features/public/components/PricingPage").then((m) => m.PricingPage)) }
    : { path: "/pricing", element: <Navigate to="/" replace /> },
  FEATURES.billing
    ? { path: "/refund-policy", lazy: publicPage(() => import("@/features/public/components/RefundPolicyPage").then((m) => m.RefundPolicyPage)) }
    : { path: "/refund-policy", element: <Navigate to="/" replace /> },

  {
    path: "/",
    element: <AppRoot />,
    children: [
      {
        index: true,
        lazy: async () => {
          const { HomePage } = await PUBLIC_PAGE_LOADERS.home();
          return { element: <IndexRedirect home={<HomePage />} /> };
        },
      },
      {
        element: <RoleGuard allowedRoles={[Role.Listener, Role.Creator, Role.LabelManager, Role.Admin]} />,
        children: [
          {
            element: <AppLayout />,
            children: [
              // ── Admin platform ─────────────────────────────────────────────
              {
                path: "platform",
                element: <RoleGuard allowedRoles={[Role.Admin]} />,
                children: [
                  { index: true,               lazy: page(() => import("@/features/platform/components/AdminDashboardPage").then((m) => m.AdminDashboardPage)) },
                  { path: "traffic",           lazy: page(() => import("@/features/platform/components/LiveTrafficPage").then((m) => m.LiveTrafficPage)) },
                  {
                    path: "plans",
                    children: [
                      { index: true,        lazy: page(() => import("@/features/platform/components/PlanManagementPage").then((m) => m.PlanManagementPage)) },
                      { path: "new",        lazy: page(() => import("@/features/platform/components/PlanEditPage").then((m) => m.PlanEditPage)) },
                      { path: ":planId/edit", lazy: page(() => import("@/features/platform/components/PlanEditPage").then((m) => m.PlanEditPage)) },
                    ],
                  },
                  // Dormant modules: routed only when the module's switch is on (shared/config/features.ts).
                  ...(FEATURES.billing
                    ? [{ path: "subscriptions", lazy: page(() => import("@/features/platform/components/SubscriptionOversightPage").then((m) => m.SubscriptionOversightPage)) }]
                    : []),
                  ...(FEATURES.referrals
                    ? [{ path: "referrals", lazy: page(() => import("@/features/platform/components/PlatformReferralPage").then((m) => m.PlatformReferralPage)) }]
                    : []),
                  { path: "feedback",          lazy: page(() => import("@/features/feedback/components/FeedbackInboxPage").then((m) => m.FeedbackInboxPage)) },
                  { path: "help-insights",     lazy: page(() => import("@/features/platform/components/HelpInsightsPage").then((m) => m.HelpInsightsPage)) },
                  { path: "audit-log",         lazy: page(() => import("@/features/platform/components/AuditLogPage").then((m) => m.AuditLogPage)) },
                  { path: "moderation",        lazy: page(() => import("@/features/moderation/components/ModerationQueuePage").then((m) => m.ModerationQueuePage)) },
                  { path: "recently-deleted",  lazy: page(() => import("@/features/tracks/components/RecentlyDeletedPage").then((m) => m.RecentlyDeletedPage)) },
                  // The template's conduct-report inbox became the moderation queue (risk-areas P5).
                  { path: "conduct-reports",   element: <Navigate to="/platform/moderation" replace /> },
                  { path: "ai-provenance",     lazy: page(() => import("@/features/tracks/components/AiGeneratorsAdminPage").then((m) => m.AiGeneratorsAdminPage)) },
                  { path: "genres",            lazy: page(() => import("@/features/tracks/components/GenresAdminPage").then((m) => m.GenresAdminPage)) },
                  { path: "ai-detection",      lazy: page(() => import("@/features/tracks/components/AiDetectionAdminPage").then((m) => m.AiDetectionAdminPage)) },
                  { path: "charts",            lazy: page(() => import("@/features/plays/components/ChartsAdminPage").then((m) => m.ChartsAdminPage)) },
                  { path: "audio-cost",        lazy: page(() => import("@/features/platform/components/AudioCostPage").then((m) => m.AudioCostPage)) },
                  { path: "creators/:artistId/uploads", lazy: page(() => import("@/features/tracks/components/CreatorQuotaAdminPage").then((m) => m.CreatorQuotaAdminPage)) },
                ],
              },

              // ── Shared: artists ─────────────────────────────────────────────
              {
                path: "artists",
                element: <RoleGuard allowedRoles={[Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [
                  { index: true, element: <Navigate to="me" replace /> },
                  { path: "me", lazy: page(() => import("@/features/artists/components/MyArtistProfileRedirect").then((m) => m.MyArtistProfileRedirect)) },
                  { path: ":id", lazy: page(() => import("@/features/artists/components/ArtistDetailPage").then((m) => m.ArtistDetailPage)) },
                ],
              },

              // ── Owner: promo codes (dormant, behind FEATURES.promoCodes) ────
              ...(FEATURES.promoCodes ? [{
                path: "promo-codes",
                element: <RoleGuard allowedRoles={[Role.LabelManager, Role.Admin]} />,
                children: [
                  { index: true, lazy: page(() => import("@/features/promo-codes/components/PromoCodeListPage").then((m) => m.PromoCodeListPage)) },
                  { path: "new", lazy: page(() => import("@/features/promo-codes/components/CreatePromoCodePage").then((m) => m.CreatePromoCodePage)) },
                  { path: ":id", lazy: page(() => import("@/features/promo-codes/components/PromoCodeDetailPage").then((m) => m.PromoCodeDetailPage)) },
                ],
              }] : []),

              // ── Creator: own tracks and releases (risk-areas P2) ─────────────
              {
                path: "creator/tracks",
                element: <RoleGuard allowedRoles={[Role.Creator, Role.Admin]} />,
                children: [
                  { index: true, lazy: page(() => import("@/features/tracks/components/CreatorCatalogPage").then((m) => m.CreatorCatalogPage)) },
                  { path: ":id", lazy: page(() => import("@/features/tracks/components/CreatorTrackPage").then((m) => m.CreatorTrackPage)) },
                ],
              },

              // ── Notifications log ───────────────────────────────────────────
              {
                path: "notifications",
                element: <RoleGuard allowedRoles={[Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, lazy: page(() => import("@/features/notifications/components/NotificationLogListPage").then((m) => m.NotificationLogListPage)) }],
              },

              // ── Owner: billing (dormant, behind FEATURES.billing) ───────────
              ...(FEATURES.billing ? [{
                path: "billing",
                element: <RoleGuard allowedRoles={[Role.LabelManager, Role.Admin]} />,
                children: [
                  { index: true, lazy: page(() => import("@/features/billing/components/BillingPage").then((m) => m.BillingPage)) },
                  { path: "subscribe", lazy: page(() => import("@/features/billing/components/SubscribePage").then((m) => m.SubscribePage)) },
                ],
              }] : []),

              // ── Creator: moderation notices and appeals (risk-areas P5; was "conduct reports") ──
              {
                path: "creator/moderation",
                element: <RoleGuard allowedRoles={[Role.Creator, Role.Admin]} />,
                children: [
                  { index: true, lazy: page(() => import("@/features/moderation/components/ModerationNoticesPage").then((m) => m.ModerationNoticesPage)) },
                ],
              },
              { path: "conduct-reports", element: <Navigate to="/creator/moderation" replace /> },

              // ── Auth: account settings ───────────────────────────────────────
              // D51 (AS8): the Account page, for every role; the pages below are its actions.
              {
                path: "account",
                element: <RoleGuard allowedRoles={[Role.Listener, Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, lazy: page(() => import("@/features/account/components/AccountPage").then((m) => m.AccountPage)) }],
              },
              {
                path: "account/set-password",
                element: <RoleGuard allowedRoles={[Role.Listener, Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, lazy: page(() => import("@/features/account/components/SetPasswordPage").then((m) => m.SetPasswordPage)) }],
              },
              {
                path: "account/change-password",
                element: <RoleGuard allowedRoles={[Role.Listener, Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, lazy: page(() => import("@/features/auth/components/ChangePasswordPage").then((m) => m.ChangePasswordPage)) }],
              },
              {
                path: "account/change-email",
                element: <RoleGuard allowedRoles={[Role.Listener, Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, lazy: page(() => import("@/features/auth/components/RequestChangeEmailPage").then((m) => m.RequestChangeEmailPage)) }],
              },
              {
                path: "account/delete",
                element: <RoleGuard allowedRoles={[Role.Listener, Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, lazy: page(() => import("@/features/account/components/DeleteAccountPage").then((m) => m.DeleteAccountPage)) }],
              },
            ],
          },
        ],
      },
    ],
  },
  {
    path: "*",
    lazy: async () => {
      const { NotFoundPage: Page } = await import("@/features/public/components/NotFoundPage");
      return { element: <NotFoundRoute Page={Page} /> };
    },
  },
];

// S03: a record opened from far down a list used to open its detail page scrolled to the same depth, and
// going back lost the list position. ScrollRestoration starts each new page at the top and puts a page you
// return to (browser back) where you left it. It needs a data router, so it wraps the real router only;
// tests mount `routes` and AppRoot directly.
// SF7 (D29): every full document load has the location key "default", so with the default key a hard navigation
// (a typed URL, a reload, page.goto) restored whatever page last saved under "default" in this tab and could open
// scrolled down. Fresh loads are keyed by their path instead; in-app navigations keep their own keys.
// D60 (PD86, PD151): the persistent player is mounted here, the element of every route, so its one <audio> and its bar
// survive every route change: the public catalog pages (charts, track, release, genre, creator) are siblings of AppRoot,
// not its children, so AppRoot would not cover them.
// D67: ScrollRestoration scrolls once, while a list is still its loading rows and the page is too short to reach the
// saved place. useHoldRestoredScroll finishes the job when the rows have arrived.
const readRestoredScroll = () => router.state.restoreScrollPosition;

function ScrollRestorationRoot() {
  useHoldRestoredScroll(readRestoredScroll);
  return (
    <>
      <ScrollRestoration getKey={(location) => (location.key === "default" ? location.pathname : location.key)} />
      <Outlet />
      <PlayerHost />
    </>
  );
}

export const router = createBrowserRouter([
  { element: <ScrollRestorationRoot />, HydrateFallback: RouteHydrateFallback, children: routes },
]);
