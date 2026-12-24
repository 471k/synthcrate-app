import { Outlet, useNavigate } from "react-router-dom";
import { Activity, BarChart3, Calculator, CreditCard, HelpCircle, LayoutDashboard, MessageSquare, PenLine, Receipt, ScanSearch, ScrollText, Share2, ShieldAlert, Sparkles, Tags, Trash2 } from "lucide-react";
import { UserMenu } from "@/shared/components/UserMenu";
import { HeaderActions } from "@/shared/components/HeaderActions";
import { HEADER_FOLD_BELOW_REM, useHeaderFold } from "@/shared/hooks/useHeaderFold";
import { NavDrawer } from "@/shared/components/NavDrawer";
import { AppSidebar } from "@/shared/components/AppSidebar";
import { SidebarToggle } from "@/shared/components/SidebarToggle";
import { useNavShell } from "@/shared/hooks/useNavShell";
import { withNavBadges } from "@/shared/utils/navSections";
import type { NavSection } from "@/shared/types/navItem";
import { useAppDispatch } from "@/app/hooks";
import { logout } from "@/features/auth/authSlice";
import { useGetFeedbackReportsQuery } from "@/features/feedback/feedbackApi";
import { AudioCostBanner } from "@/features/platform/components/AudioCostBanner";
import { useGetReportsQuery } from "@/features/moderation/moderationApi";
import { useAdminNotificationHub } from "@/shared/hooks/useAdminNotificationHub";
import { MAIN_CONTENT_ID, SkipToContent } from "@/shared/components/SkipToContent";
import { FEATURES } from "@/shared/config/features";

const ICON = "h-4 w-4";

const NAV_SECTIONS: NavSection[] = [
  {
    id: "overview",
    entries: [
      { label: "Dashboard", href: "/platform", icon: <LayoutDashboard className={ICON} />, tourId: "admin-dashboard-nav", end: true },
    ],
  },
  {
    id: "observe",
    label: "Observe",
    entries: [
      { label: "Live Traffic", href: "/platform/traffic",   icon: <Activity className={ICON} />,   tourId: "admin-traffic-nav" },
      { label: "Audit Log",    href: "/platform/audit-log", icon: <ScrollText className={ICON} />, tourId: "admin-audit-log-nav" },
    ],
  },
  {
    // The template's Studios and Reports pages went with the studios (P1/P3). Plans is always on (P4.3);
    // Subscriptions and Referrals belong to dormant modules and show only when their switch is on.
    id: "billing",
    label: "Billing",
    entries: [
      { label: "Plans", href: "/platform/plans", icon: <CreditCard className={ICON} />, tourId: "admin-plans-nav" },
      ...(FEATURES.billing
        ? [{ label: "Subscriptions", href: "/platform/subscriptions", icon: <Receipt className={ICON} />, tourId: "admin-subscriptions-nav" }]
        : []),
      ...(FEATURES.referrals
        ? [{ label: "Referrals", href: "/platform/referrals", icon: <Share2 className={ICON} /> }]
        : []),
    ],
  },
  {
    id: "support",
    label: "Support",
    entries: [
      { label: "Feedback",        href: "/platform/feedback",        icon: <MessageSquare className={ICON} /> },
      { label: "Moderation",      href: "/platform/moderation",      icon: <ShieldAlert className={ICON} />, tourId: "admin-moderation-nav" },
      { label: "Recently deleted", href: "/platform/recently-deleted", icon: <Trash2 className={ICON} />,     tourId: "admin-recently-deleted-nav" },
      { label: "AI Provenance",   href: "/platform/ai-provenance",   icon: <Sparkles className={ICON} />,   tourId: "admin-ai-provenance-nav" },
      { label: "Genres",          href: "/platform/genres",          icon: <Tags className={ICON} />,       tourId: "admin-genres-nav" },
      { label: "AI Detection",    href: "/platform/ai-detection",    icon: <ScanSearch className={ICON} />, tourId: "admin-ai-detection-nav" },
      { label: "Charts",          href: "/platform/charts",          icon: <BarChart3 className={ICON} />,  tourId: "admin-charts-nav" },
      { label: "Audio cost",      href: "/platform/audio-cost",      icon: <Calculator className={ICON} />, tourId: "admin-audio-cost-nav" },
      { label: "Help Insights",   href: "/platform/help-insights",   icon: <HelpCircle className={ICON} /> },
    ],
  },
];

export function AdminLayout() {
  useAdminNotificationHub();
  const dispatch = useAppDispatch();
  const navigate = useNavigate();
  const { navOpen, setNavOpen, revealTourId, onBeforeTourStep, onTourEnd, navModal } = useNavShell();
  const { data: openFeedback } = useGetFeedbackReportsQuery({ status: "Open" });
  const openCount = openFeedback?.length ?? 0;
  const { data: openReports } = useGetReportsQuery({ status: "Open", page: 1, pageSize: 1 });
  const openReportCount = openReports?.totalCount ?? 0;
  const navSections: NavSection[] = withNavBadges(NAV_SECTIONS, {
    "Feedback": openCount,
    "Moderation": openReportCount,
  });

  function handleLogout() {
    dispatch(logout());
    navigate("/login", { replace: true });
  }

  const { ref: headerRef, folded: headerFolded } = useHeaderFold<HTMLElement>(HEADER_FOLD_BELOW_REM.admin);
  return (
    // data-area: the admin area has no glow, dialogs included (PD163; index.css reads it on <body>).
    <div data-area="admin" className="min-h-screen flex flex-col bg-background">
      <SkipToContent />
      <AudioCostBanner />
      <header ref={headerRef} className="flex items-center gap-2 px-4 sm:px-6 h-14 border-b bg-background sticky top-0 z-20">
        <SidebarToggle />
        <PenLine className="h-5 w-5" />
        {/* Folded, the title gives its room to the controls (S05: 200% text on a phone); the drawer still names it. */}
        {!headerFolded && <span className="font-semibold tracking-tight">Platform Admin</span>}

        <NavDrawer sections={navSections} title="Platform Admin" open={navOpen} onOpenChange={setNavOpen} revealTourId={revealTourId} modal={navModal} />

        {/* Help is the admin's only foldable control, so it stays inline: a one-item menu would save nothing. */}
        <HeaderActions
          folded={headerFolded}
          help={{ onBeforeTourStep, onTourEnd }}
          userMenu={<UserMenu onLogout={handleLogout} compact={headerFolded} />}
        />
      </header>

      <div className="flex flex-1 min-h-0">
        <AppSidebar sections={navSections} revealTourId={revealTourId} />
        <div id={MAIN_CONTENT_ID} tabIndex={-1} className="flex-1 min-w-0 focus:outline-none">
          <Outlet />
        </div>
      </div>
    </div>
  );
}
