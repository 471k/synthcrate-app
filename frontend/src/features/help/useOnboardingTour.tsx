import { useState } from "react";
import { useGetOnboardingTourStatusQuery, useMarkOnboardingTourCompleteMutation } from "./onboardingApi";
import { OnboardingTour, type TourStep } from "@/shared/components/OnboardingTour";
import { listenerTourSteps } from "./tours/listenerTour";
import { creatorTourSteps } from "./tours/creatorTour";
import { labelManagerTourSteps } from "./tours/labelManagerTour";
import { adminTourSteps } from "./tours/adminTour";
import { foldHelpStep } from "./tours/headerFold";
import { Role } from "@/shared/types/roles";

const STEPS_BY_ROLE: Record<Role, TourStep[]> = {
  [Role.Listener]:     listenerTourSteps,
  [Role.Creator]:      creatorTourSteps,
  [Role.LabelManager]: labelManagerTourSteps,
  [Role.Admin]:        adminTourSteps,
};

/** Every role's steps are fixed now (extraction P5): the template's conditional client and owner steps, and
 * the props that told the tour whether their targets would render, went with the tattoo domain. A role with no
 * steps (the label-manager stub) never gets a tour. */
export function useOnboardingTour(
  role: Role | null, onBeforeStep?: (step: TourStep) => void, onTourEnd?: () => void, headerFolded = false,
) {
  const [forceActive, setForceActive] = useState(false);
  // Hides the tour immediately on skip/complete without waiting for the
  // invalidated status query to refetch over the network.
  const [dismissed, setDismissed] = useState(false);
  const { data: status } = useGetOnboardingTourStatusQuery(
    { role: role ?? "" },
    { skip: !role },
  );
  const [markComplete] = useMarkOnboardingTourCompleteMutation();
  // The header's fold is the same value that renders the Help button or "More", so the last step points at
  // whichever is there (headerFold.ts).
  const steps = role ? foldHelpStep(STEPS_BY_ROLE[role], headerFolded) : [];

  const shouldShow = !!role && !dismissed && steps.length > 0
    && (forceActive || (status !== undefined && !status.hasCompletedTour));

  function finish() {
    setDismissed(true);
    setForceActive(false);
    onTourEnd?.();
    if (role) markComplete({ role }).unwrap().catch(() => {});
  }

  function restartTour() {
    setDismissed(false);
    setForceActive(true);
  }

  const tourElement = shouldShow && role
    ? <OnboardingTour steps={steps} onComplete={finish} onSkip={finish} onBeforeStep={onBeforeStep} />
    : null;

  return { tourElement, restartTour };
}
