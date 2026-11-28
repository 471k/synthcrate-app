import { Link } from "react-router-dom";
import { AlertTriangle } from "lucide-react";
import { useGetAudioCostStatusQuery } from "../audioCostApi";

/**
 * Admin banner (risk-areas P7.4): shown only when a monthly audio budget is set (F6, unset by default) and the daily
 * estimate has crossed the alert threshold. It informs; nothing is paused.
 */
export function AudioCostBanner() {
  const { data } = useGetAudioCostStatusQuery();
  if (!data?.alert || data.monthToDateEstimateUsd === null || data.monthlyBudgetUsd === null) return null;
  return (
    <div role="status" className="flex items-center gap-2 border-b bg-amber-500/10 px-4 py-2 text-sm">
      <AlertTriangle className="h-4 w-4 shrink-0" aria-hidden="true" />
      <span>
        Audio costs this month are estimated at ${data.monthToDateEstimateUsd.toFixed(2)}, past {data.alertThresholdPercent}% of the
        ${data.monthlyBudgetUsd.toFixed(2)} budget (an estimate).{" "}
        <Link to="/platform/audio-cost" className="underline">Open the cost model</Link>
      </span>
    </div>
  );
}
