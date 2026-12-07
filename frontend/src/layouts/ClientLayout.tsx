import { Outlet, useNavigate } from "react-router-dom";
import { BarChart3, Compass, KeyRound, Mail, PenLine, Trash2, UserRound } from "lucide-react";
import { ReadOnlyBanner } from "@/shared/components/ReadOnlyBanner";
import { PlanLimitBanner } from "@/shared/components/PlanLimitBanner";
import { UserMenu } from "@/shared/components/UserMenu";
import { HeaderActions } from "@/shared/components/HeaderActions";
import { HEADER_FOLD_BELOW_REM, useHeaderFold } from "@/shared/hooks/useHeaderFold";
import { NavDrawer } from "@/shared/components/NavDrawer";
import { AppSidebar } from "@/shared/components/AppSidebar";
import { SidebarToggle } from "@/shared/components/SidebarToggle";
import { useNavShell } from "@/shared/hooks/useNavShell";
import type { NavSection } from "@/shared/types/navItem";
import { useAppDispatch } from "@/app/hooks";
import { logout } from "@/features/auth/authSlice";
import { useSignalR } from "@/shared/hooks/useSignalR";
import { Wordmark } from "@/shared/components/Wordmark";
import { MAIN_CONTENT_ID, SkipToContent } from "@/shared/components/SkipToContent";

const ICON = "h-4 w-4";

// The client role is the listener (instructions §3). The template's client menu was bookings, studios,
// messages, waitlist, designs, packages, forms, profile and saved cards, all tattoo-studio surfaces removed
// in the extraction (2026-11-25). The listener's real menu arrives with the risk-areas run.
const NAV_SECTIONS: NavSection[] = [
  {
    id: "overview",
    entries: [
      { label: "Discover", href: "/discover", icon: <Compass className={ICON} />, tourId: "listener-discover-nav" },
      { label: "Charts",   href: "/charts/top-100", icon: <BarChart3 className={ICON} />, tourId: "listener-charts-nav" },
    ],
  },
  {
    id: "account",
    label: "Account",
    entries: [
      { label: "Overview",        href: "/account",                 icon: <UserRound className={ICON} /> },
      { label: "Change password", href: "/account/change-password", icon: <KeyRound className={ICON} /> },
      { label: "Change email",    href: "/account/change-email",    icon: <Mail className={ICON} /> },
      { label: "Delete account",  href: "/account/delete",          icon: <Trash2 className={ICON} /> },
    ],
  },
];

export function ClientLayout() {
  const dispatch  = useAppDispatch();
  const navigate  = useNavigate();
  useSignalR();
  const { navOpen, setNavOpen, revealTourId, onBeforeTourStep, onTourEnd, navModal } = useNavShell();

  function handleLogout() {
    dispatch(logout());
    navigate("/login", { replace: true });
  }

  const { ref: headerRef, folded: headerFolded } = useHeaderFold<HTMLElement>(HEADER_FOLD_BELOW_REM.client);
  return (
    <div className="min-h-screen flex flex-col bg-background">
      <SkipToContent />
      <ReadOnlyBanner />
      <PlanLimitBanner />
      <header ref={headerRef} className="@container flex items-center gap-2 px-4 sm:px-6 h-14 border-b bg-background sticky top-0 z-20">
        <SidebarToggle />
        <PenLine className="h-5 w-5" />
        {!headerFolded && <Wordmark />}

        <NavDrawer sections={NAV_SECTIONS} title="SynthCrate" open={navOpen} onOpenChange={setNavOpen} revealTourId={revealTourId} modal={navModal} />

        <HeaderActions
          folded={headerFolded}
          help={{ onBeforeTourStep, onTourEnd }}
          userMenu={<UserMenu onLogout={handleLogout} compact={headerFolded} />}
        />
      </header>

      <div className="flex flex-1 min-h-0">
        <AppSidebar sections={NAV_SECTIONS} revealTourId={revealTourId} />
        <div id={MAIN_CONTENT_ID} tabIndex={-1} className="flex-1 min-w-0 focus:outline-none">
          <Outlet />
        </div>
      </div>
    </div>
  );
}
