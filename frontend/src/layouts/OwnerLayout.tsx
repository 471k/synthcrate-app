import { useCallback, useState } from "react";
import type { TourStep } from "@/shared/components/OnboardingTour";
import { Outlet, useNavigate } from "react-router-dom";
import { ImagePlus, PenLine, Receipt, ShieldAlert, Tag } from "lucide-react";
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
import { useGetSubscriptionQuery } from "@/features/billing/billingApi";
import { FeedbackDialog } from "@/features/feedback/components/FeedbackDialog";
import { Wordmark } from "@/shared/components/Wordmark";
import { MAIN_CONTENT_ID, SkipToContent } from "@/shared/components/SkipToContent";
import { FEATURES } from "@/shared/config/features";

const ICON = "h-4 w-4";

// The owner role is the dormant label_manager (instructions §3). The template's owner shell ran a tattoo
// studio (dashboard, schedule, clients, designs, payments, deposit rules, booth rent, services, packages,
// gift cards, campaigns, reports, studio settings); those went with the tattoo domain in the extraction
// (2026-11-25), and what is left is this minimal shell until labels are designed.
const OWNER_SECTIONS: NavSection[] = [
  {
    id: "overview",
    entries: [
      { label: "My profile",      href: "/artists/me",      icon: <ImagePlus className={ICON} /> },
      { label: "Conduct Reports", href: "/conduct-reports", icon: <ShieldAlert className={ICON} /> },
    ],
  },
  // Dormant modules: shown only when their switch is on (shared/config/features.ts).
  ...(FEATURES.promoCodes || FEATURES.billing ? [{
    id: "dormant",
    label: "Dormant",
    entries: [
      ...(FEATURES.promoCodes ? [{ label: "Promo Codes", href: "/promo-codes", icon: <Tag className={ICON} /> }] : []),
      ...(FEATURES.billing    ? [{ label: "Billing",     href: "/billing",     icon: <Receipt className={ICON} /> }] : []),
    ],
  }] : []),
];

export function OwnerLayout() {
  const dispatch = useAppDispatch();
  const navigate = useNavigate();
  useSignalR();
  const [feedbackOpen, setFeedbackOpen] = useState(false);
  const { navOpen, setNavOpen, revealTourId, onBeforeTourStep, onTourEnd, navModal } = useNavShell();
  // Primes RTK Query caches so subscription + suspension state is known before child forms render.
  // Skipped while Billing is off: its endpoint is not mapped, so the call could only fail.
  useGetSubscriptionQuery(undefined, { skip: !FEATURES.billing });

  const navSections: NavSection[] = OWNER_SECTIONS;

  function handleLogout() {
    dispatch(logout());
    navigate("/login", { replace: true });
  }

  const { ref: headerRef, folded: headerFolded } = useHeaderFold<HTMLElement>(HEADER_FOLD_BELOW_REM.owner);
  const onBeforeOwnerTourStep = useCallback((step: TourStep) => {
    onBeforeTourStep(step);
    if (headerFolded && step.inNavDrawerBelowSm) setNavOpen(true);
  }, [onBeforeTourStep, headerFolded, setNavOpen]);
  return (
    <div className="min-h-screen flex flex-col bg-background">
      <SkipToContent />
      <ReadOnlyBanner />
      <PlanLimitBanner />
      <header ref={headerRef} className="@container flex items-center gap-2 px-4 sm:px-6 h-14 border-b bg-background sticky top-0 z-20">
        <SidebarToggle />
        <PenLine className="h-5 w-5" />
        {!headerFolded && <Wordmark />}
        <NavDrawer
          sections={navSections}
          title="SynthCrate"
          open={navOpen}
          onOpenChange={setNavOpen}
          revealTourId={revealTourId}
          modal={navModal}
        />
        <HeaderActions
          folded={headerFolded}
          onFeedback={() => setFeedbackOpen(true)}
          help={{ onBeforeTourStep: onBeforeOwnerTourStep, onTourEnd }}
          userMenu={<UserMenu onLogout={handleLogout} compact={headerFolded} />}
        />
      </header>

      <div className="flex flex-1 min-h-0">
        <AppSidebar sections={navSections} revealTourId={revealTourId} />
        <div id={MAIN_CONTENT_ID} tabIndex={-1} className="flex-1 min-w-0 focus:outline-none">
          <Outlet />
        </div>
      </div>
      <FeedbackDialog open={feedbackOpen} onOpenChange={setFeedbackOpen} />
    </div>
  );
}
