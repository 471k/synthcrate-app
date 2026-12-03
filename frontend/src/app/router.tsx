import { useEffect } from "react";
import { Navigate, Outlet, ScrollRestoration, createBrowserRouter, useLocation, useNavigate } from "react-router-dom";
import type { Location } from "react-router-dom";
import { LoginPage, ForgotPasswordPage, ResetPasswordPage, ChangePasswordPage, RequestChangeEmailPage, ConfirmChangeEmailPage, VerifyEmailPage, ClientRegisterPage, CreatorRegisterPage } from "@/features/auth";
import { DeleteAccountPage } from "@/features/account/components/DeleteAccountPage";
import { AiDetectionAdminPage, AiGeneratorsAdminPage, CreatorCatalogPage, CreatorQuotaAdminPage, CreatorTrackPage, GenrePage, PublicReleasePage, PublicTrackPage } from "@/features/tracks";
import { AudioCostPage } from "@/features/platform/components/AudioCostPage";
import { RecentlyDeletedPage } from "@/features/tracks/components/RecentlyDeletedPage";
import { ChartPage, ChartsAdminPage } from "@/features/plays";
import { BillingPage, SubscribePage } from "@/features/billing";
import { ArtistDetailPage, MyArtistProfileRedirect } from "@/features/artists";
import { PromoCodeListPage, PromoCodeDetailPage, CreatePromoCodePage } from "@/features/promo-codes";
import { NotificationLogListPage } from "@/features/notifications";
import {
  AdminDashboardPage,
  PlanManagementPage,
  PlanEditPage,
  SubscriptionOversightPage,
  PlatformReferralPage,
  HelpInsightsPage,
  AuditLogPage,
  LiveTrafficPage,
} from "@/features/platform";
import { FeedbackInboxPage } from "@/features/feedback";
import { PublicCreatorPage, DiscoverPage, HomePage, PrivacyPolicyPage, TermsOfServicePage, RefundPolicyPage, ContactPage, NotFoundPage, PricingPage } from "@/features/public";
import { ModerationNoticesPage, ModerationQueuePage } from "@/features/moderation";
import { ErrorBoundary } from "@/shared/components/ErrorBoundary";
import { ClientLayout } from "@/layouts/ClientLayout";
import { ArtistLayout } from "@/layouts/ArtistLayout";
import { OwnerLayout } from "@/layouts/OwnerLayout";
import { AdminLayout } from "@/layouts/AdminLayout";
import { Role } from "@/shared/types/roles";
import { FEATURES } from "@/shared/config/features";
import { logout } from "@/features/auth/authSlice";
import { clearSessionExpired } from "@/features/ui/uiSlice";
import { useAppDispatch, useAppSelector } from "./hooks";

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

export function RoleGuard({ allowedRoles }: { allowedRoles: Role[] }) {
  const role = useAppSelector((s) => s.auth.role);
  const location = useLocation();

  if (!role) return <Navigate to={loginPathFor(location)} replace />;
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

function IndexRedirect() {
  const role = useAppSelector((s) => s.auth.role);
  // A signed-out visit to / gets the catalog front page (UX2, 2026-11-28): charts, new tracks and genres.
  // Signed-in users still go to their role home (a listener lands on /discover, where the tour mounts).
  if (!role) return <HomePage />;
  return <Navigate to={getRoleRedirectPath(role)} replace />;
}

// Any URL no route matches gets a real "Page not found" instead of a silent redirect, so a broken
// link is visible and the user chooses where to go next.
function NotFoundRoute() {
  const role = useAppSelector((s) => s.auth.role);
  if (!role) return <NotFoundPage homePath="/" homeLabel="Go to the home page" showDiscover />;
  return <NotFoundPage homePath={getRoleRedirectPath(role)} homeLabel="Back to SynthCrate" />;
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

export const routes = [
  { path: "/login",           element: <LoginPage /> },
  { path: "/forgot-password", element: <ForgotPasswordPage /> },
  { path: "/reset-password",  element: <ResetPasswordPage /> },
  { path: "/verify-email",    element: <VerifyEmailPage /> },
  { path: "/confirm-change-email", element: <ConfirmChangeEmailPage /> },
  // The template's /register was studio registration (removed with the studios feature in the
  // extraction, 2026-11-25); /register is listener sign-up and /creator-register creator sign-up.
  { path: "/register",        element: <ClientRegisterPage /> },
  { path: "/client-register", element: <Navigate to="/register" replace /> },
  // Direct creator sign-up (P2, Phi 2026-11-25).
  { path: "/creator-register", element: <CreatorRegisterPage /> },
  { path: "/discover",        element: <DiscoverPage /> },
  { path: "/artist/:slug",            element: <PublicCreatorPage /> },
  { path: "/track/:slug",             element: <PublicTrackPage /> },
  { path: "/release/:slug",           element: <PublicReleasePage /> },
  { path: "/genre/:slug",             element: <GenrePage /> },
  { path: "/charts",                  element: <Navigate to="/charts/top-100" replace /> },
  { path: "/charts/:type",            element: <ChartPage /> },

  // ── Public policy / legal surfaces ───────────────────────────────────────────
  { path: "/privacy",         element: <PrivacyPolicyPage /> },
  { path: "/terms",           element: <TermsOfServicePage /> },
  { path: "/contact",         element: <ContactPage /> },
  // UX9 (2026-11-28): the tattoo-era Features and FAQ pages were deleted; old links go home. nginx answers them
  // with a 301 first (nginx.conf.template), so this redirect only covers in-app navigation and `pnpm dev`.
  { path: "/features",        element: <Navigate to="/" replace /> },
  { path: "/faq",             element: <Navigate to="/" replace /> },
  // Pricing and the refund policy describe the dormant Billing module, so they are routed only while its switch is
  // on, like /platform/subscriptions (no nginx rule: the switch is build-time and a 301 would outlive it).
  { path: "/pricing",         element: FEATURES.billing ? <PricingPage /> : <Navigate to="/" replace /> },
  { path: "/refund-policy",   element: FEATURES.billing ? <RefundPolicyPage /> : <Navigate to="/" replace /> },

  {
    path: "/",
    element: <AppRoot />,
    children: [
      { index: true, element: <IndexRedirect /> },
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
                  { index: true,               element: <ErrorBoundary><AdminDashboardPage /></ErrorBoundary> },
                  { path: "traffic",           element: <ErrorBoundary><LiveTrafficPage /></ErrorBoundary> },
                  {
                    path: "plans",
                    children: [
                      { index: true,        element: <ErrorBoundary><PlanManagementPage /></ErrorBoundary> },
                      { path: "new",        element: <ErrorBoundary><PlanEditPage /></ErrorBoundary> },
                      { path: ":planId/edit", element: <ErrorBoundary><PlanEditPage /></ErrorBoundary> },
                    ],
                  },
                  // Dormant modules: routed only when the module's switch is on (shared/config/features.ts).
                  ...(FEATURES.billing
                    ? [{ path: "subscriptions", element: <ErrorBoundary><SubscriptionOversightPage /></ErrorBoundary> }]
                    : []),
                  ...(FEATURES.referrals
                    ? [{ path: "referrals", element: <ErrorBoundary><PlatformReferralPage /></ErrorBoundary> }]
                    : []),
                  { path: "feedback",          element: <ErrorBoundary><FeedbackInboxPage /></ErrorBoundary> },
                  { path: "help-insights",     element: <ErrorBoundary><HelpInsightsPage /></ErrorBoundary> },
                  { path: "audit-log",         element: <ErrorBoundary><AuditLogPage /></ErrorBoundary> },
                  { path: "moderation",        element: <ErrorBoundary><ModerationQueuePage /></ErrorBoundary> },
                  { path: "recently-deleted",  element: <ErrorBoundary><RecentlyDeletedPage /></ErrorBoundary> },
                  // The template's conduct-report inbox became the moderation queue (risk-areas P5).
                  { path: "conduct-reports",   element: <Navigate to="/platform/moderation" replace /> },
                  { path: "ai-provenance",     element: <ErrorBoundary><AiGeneratorsAdminPage /></ErrorBoundary> },
                  { path: "ai-detection",      element: <ErrorBoundary><AiDetectionAdminPage /></ErrorBoundary> },
                  { path: "charts",            element: <ErrorBoundary><ChartsAdminPage /></ErrorBoundary> },
                  { path: "audio-cost",        element: <ErrorBoundary><AudioCostPage /></ErrorBoundary> },
                  { path: "creators/:artistId/uploads", element: <ErrorBoundary><CreatorQuotaAdminPage /></ErrorBoundary> },
                ],
              },

              // ── Shared: artists ─────────────────────────────────────────────
              {
                path: "artists",
                element: <RoleGuard allowedRoles={[Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [
                  { index: true, element: <Navigate to="me" replace /> },
                  { path: "me", element: <ErrorBoundary><MyArtistProfileRedirect /></ErrorBoundary> },
                  { path: ":id", element: <ErrorBoundary><ArtistDetailPage /></ErrorBoundary> },
                ],
              },

              // ── Owner: promo codes (dormant, behind FEATURES.promoCodes) ────
              ...(FEATURES.promoCodes ? [{
                path: "promo-codes",
                element: <RoleGuard allowedRoles={[Role.LabelManager, Role.Admin]} />,
                children: [
                  { index: true, element: <ErrorBoundary><PromoCodeListPage /></ErrorBoundary> },
                  { path: "new", element: <ErrorBoundary><CreatePromoCodePage /></ErrorBoundary> },
                  { path: ":id", element: <ErrorBoundary><PromoCodeDetailPage /></ErrorBoundary> },
                ],
              }] : []),

              // ── Creator: own tracks and releases (risk-areas P2) ─────────────
              {
                path: "creator/tracks",
                element: <RoleGuard allowedRoles={[Role.Creator, Role.Admin]} />,
                children: [
                  { index: true, element: <ErrorBoundary><CreatorCatalogPage /></ErrorBoundary> },
                  { path: ":id", element: <ErrorBoundary><CreatorTrackPage /></ErrorBoundary> },
                ],
              },

              // ── Notifications log ───────────────────────────────────────────
              {
                path: "notifications",
                element: <RoleGuard allowedRoles={[Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, element: <ErrorBoundary><NotificationLogListPage /></ErrorBoundary> }],
              },

              // ── Owner: billing (dormant, behind FEATURES.billing) ───────────
              ...(FEATURES.billing ? [{
                path: "billing",
                element: <RoleGuard allowedRoles={[Role.LabelManager, Role.Admin]} />,
                children: [
                  { index: true, element: <ErrorBoundary><BillingPage /></ErrorBoundary> },
                  { path: "subscribe", element: <ErrorBoundary><SubscribePage /></ErrorBoundary> },
                ],
              }] : []),

              // ── Creator: moderation notices and appeals (risk-areas P5; was "conduct reports") ──
              {
                path: "creator/moderation",
                element: <RoleGuard allowedRoles={[Role.Creator, Role.Admin]} />,
                children: [
                  { index: true, element: <ErrorBoundary><ModerationNoticesPage /></ErrorBoundary> },
                ],
              },
              { path: "conduct-reports", element: <Navigate to="/creator/moderation" replace /> },

              // ── Auth: account settings ───────────────────────────────────────
              {
                path: "account/change-password",
                element: <RoleGuard allowedRoles={[Role.Listener, Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, element: <ErrorBoundary><ChangePasswordPage /></ErrorBoundary> }],
              },
              {
                path: "account/change-email",
                element: <RoleGuard allowedRoles={[Role.Listener, Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, element: <ErrorBoundary><RequestChangeEmailPage /></ErrorBoundary> }],
              },
              {
                path: "account/delete",
                element: <RoleGuard allowedRoles={[Role.Listener, Role.Creator, Role.LabelManager, Role.Admin]} />,
                children: [{ index: true, element: <ErrorBoundary><DeleteAccountPage /></ErrorBoundary> }],
              },
            ],
          },
        ],
      },
    ],
  },
  { path: "*", element: <NotFoundRoute /> },
];

// S03: a record opened from far down a list used to open its detail page scrolled to the same depth, and
// going back lost the list position. ScrollRestoration starts each new page at the top and puts a page you
// return to (browser back) where you left it. It needs a data router, so it wraps the real router only;
// tests mount `routes` and AppRoot directly.
// SF7 (D29): every full document load has the location key "default", so with the default key a hard navigation
// (a typed URL, a reload, page.goto) restored whatever page last saved under "default" in this tab and could open
// scrolled down. Fresh loads are keyed by their path instead; in-app navigations keep their own keys.
function ScrollRestorationRoot() {
  return (
    <>
      <ScrollRestoration getKey={(location) => (location.key === "default" ? location.pathname : location.key)} />
      <Outlet />
    </>
  );
}

export const router = createBrowserRouter([{ element: <ScrollRestorationRoot />, children: routes }]);
