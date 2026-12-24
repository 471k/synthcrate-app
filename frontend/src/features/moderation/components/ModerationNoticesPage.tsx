import { useState } from "react";
import { Loader2, ShieldCheck } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { Label } from "@/shared/components/ui/label";
import { Textarea } from "@/shared/components/ui/textarea";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { apiErrorMessage } from "@/features/tracks/tracksApi";
import { useGetMyNoticesQuery, useSubmitAppealMutation } from "../moderationApi";
import { ACTION_LABELS, type ModerationNotice } from "../moderation.types";
import { StatementOfReasonsView } from "./StatementOfReasonsView";

const APPEAL_LABELS: Record<string, string> = {
  Pending: "Appeal sent: waiting for a review",
  Upheld: "Appeal upheld: the decision was reversed",
  Rejected: "Appeal not upheld: the decision stands",
};

/** A creator's moderation notices (risk-areas P5.5): each decision's frozen statement of reasons, and the appeal. */
export function ModerationNoticesPage() {
  const { data, isLoading, isError, refetch } = useGetMyNoticesQuery();

  return (
    <div className="mx-auto max-w-3xl space-y-6 px-4 py-8">
      <header className="space-y-1">
        <h1 className="font-display text-xl font-bold tracking-tight">Moderation notices</h1>
        <p className="text-sm text-muted-foreground">Decisions our team made about your tracks, releases or profile, and why.</p>
      </header>
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading notices…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">Your notices could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && data.length === 0 && (
        <ResourceEmptyState icon={<ShieldCheck className="h-10 w-10" />} heading="No notices" body="Nothing of yours has been moderated." />
      )}
      {data?.map((notice) => <NoticeCard key={notice.decisionId} notice={notice} />)}
    </div>
  );
}

function NoticeCard({ notice }: { notice: ModerationNotice }) {
  const [text, setText] = useState("");
  const [announcement, setAnnouncement] = useState("");
  const [submit, state] = useSubmitAppealMutation();
  const fieldId = `appeal-${notice.decisionId}`;

  async function onAppeal(e: React.FormEvent) {
    e.preventDefault();
    if (!text.trim()) return;
    setAnnouncement("");
    const result = await submit({ decisionId: notice.decisionId, appealText: text.trim() });
    if (!("error" in result)) {
      setText("");
      setAnnouncement("Your appeal was sent.");
    }
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle className="text-base">{ACTION_LABELS[notice.action]}: {notice.statement.targetTitle}</CardTitle>
      </CardHeader>
      <CardContent className="space-y-4">
        <StatementOfReasonsView statement={notice.statement} />
        {notice.appealStatus && (
          <div className="rounded-md border p-3 text-sm" role="status">
            <p className="font-medium">{APPEAL_LABELS[notice.appealStatus]}</p>
            {notice.appealOutcomeNote && <p className="mt-1 text-muted-foreground">{notice.appealOutcomeNote}</p>}
          </div>
        )}
        {notice.canAppeal && (
          <form onSubmit={onAppeal} className="space-y-2" noValidate>
            <Label htmlFor={fieldId}>Appeal this decision</Label>
            <p className="text-xs text-muted-foreground">
              Explain why you think it is wrong. You can include links, for example to your project files.
              {notice.appealDeadline && <> You can appeal until {new Date(notice.appealDeadline).toLocaleDateString()}.</>}
            </p>
            <Textarea id={fieldId} rows={4} maxLength={2000} value={text} onChange={(e) => setText(e.target.value)} />
            {state.error && (
              <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(state.error, "Your appeal could not be sent.")}</p>
            )}
            <Button type="submit" className="min-h-11" disabled={state.isLoading || !text.trim()}>
              {state.isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
              Send appeal
            </Button>
          </form>
        )}
        {!notice.canAppeal && !notice.appealStatus && notice.appealDeadline && (
          <p className="text-xs text-muted-foreground">The appeal window closed on {new Date(notice.appealDeadline).toLocaleDateString()}.</p>
        )}
        <LiveAnnouncement message={announcement} />
      </CardContent>
    </Card>
  );
}
