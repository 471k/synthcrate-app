import { useState } from "react";
import { ShieldAlert } from "lucide-react";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { Card, CardContent } from "@/shared/components/ui/card";
import { cn } from "@/shared/utils/cn";
import {
  useGetMyConductReportsAsArtistQuery,
} from "../conductReportsApi";
import { REPORT_CATEGORY_LABEL } from "../conductReports.types";
import type { ConductReportResponse } from "../conductReports.types";
import { STATUS_BADGE, fmt } from "./conductReportFormat";
import { ReportsList } from "./conductReportShared";

function ArtistReportCard({ report }: { report: ConductReportResponse }) {
  const [expanded, setExpanded] = useState(false);

  return (
    <Card>
      <CardContent className="p-4 space-y-2">
        <button
          type="button"
          onClick={() => setExpanded((e) => !e)}
          className="w-full text-left space-y-1.5"
          aria-expanded={expanded}
        >
          <div className="flex items-center gap-2 flex-wrap">
            {report.isHighSeverity && (
              <span className="text-xs px-1.5 py-0.5 rounded-full font-medium shrink-0 bg-red-500/15 text-red-700 dark:text-red-400 flex items-center gap-1">
                <ShieldAlert className="h-3 w-3" aria-hidden="true" /> High severity
              </span>
            )}
            <span className={cn("text-xs px-1.5 py-0.5 rounded-full font-medium shrink-0", STATUS_BADGE[report.status])}>
              {report.status}
            </span>
            <p className="text-sm font-medium truncate">{REPORT_CATEGORY_LABEL[report.category]}</p>
          </div>
          <p className="text-xs text-muted-foreground">{fmt(report.createdAt)} · Reported by Anonymous</p>
        </button>

        {expanded && (
          <div className="pt-2 space-y-2 border-t">
            <p className="text-sm text-muted-foreground whitespace-pre-wrap">{report.reason}</p>
            <p className="text-xs text-muted-foreground italic">
              The reporting client's identity is not shared with you.
            </p>
          </div>
        )}
      </CardContent>
    </Card>
  );
}

function ArtistConductReportsView() {
  const { data: reports, isLoading, isError, refetch } = useGetMyConductReportsAsArtistQuery();
  return (
    <ReportsList
      reports={reports}
      isLoading={isLoading}
      isError={isError}
      onRetry={refetch}
      emptyMessage="No reports have been filed about you."
      renderCard={(report) => <ArtistReportCard key={report.id} report={report} />}
    />
  );
}

export function ConductReportsPage() {
  // The studio owner's inbox went with the studio features (Phi, 2026-11-25): this page is a creator's own
  // reports. Admins triage every report in the platform inbox.
  useDocumentMeta({ title: "Reports About Me — SynthCrate", canonical: "/conduct-reports" });

  return (
    <div className="min-h-screen bg-background">
      <header className="flex items-center gap-2 px-6 py-3 border-b bg-background sticky top-0 z-10">
        <ShieldAlert className="h-5 w-5" />
        <span className="font-semibold tracking-tight">Reports About Me</span>
      </header>

      <main className="max-w-3xl mx-auto px-4 py-4 space-y-3">
        <ArtistConductReportsView />
      </main>
    </div>
  );
}
