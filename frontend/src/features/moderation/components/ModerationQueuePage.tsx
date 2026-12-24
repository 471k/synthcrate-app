import { useState } from "react";
import { Link } from "react-router-dom";
import { Flag, Inbox, Loader2, Scale, ShieldAlert } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
import { Textarea } from "@/shared/components/ui/textarea";
import { Card, CardContent } from "@/shared/components/ui/card";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/shared/components/ui/tabs";
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from "@/shared/components/ui/sheet";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/shared/components/ui/alert-dialog";
import { DataTable, type ColumnDef } from "@/shared/components/DataTable";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { apiErrorMessage } from "@/features/tracks/tracksApi";
import {
  useAddNoteMutation,
  useAddProtectedNameMutation,
  useAssignReportMutation,
  useDecideAppealMutation,
  useDecideOnReportMutation,
  useGetAppealsQuery,
  useGetFlagsQuery,
  useGetProtectedNamesQuery,
  useGetReportQuery,
  useGetReportsQuery,
  useRemoveProtectedNameMutation,
  useResolveFlagMutation,
  type ReportFilters,
} from "../moderationApi";
import {
  ACTIONS_FOR,
  ACTION_LABELS,
  CONFIRM_ACTIONS,
  flagTypeLabel,
  GROUNDS,
  GROUND_LABELS,
  REPORT_REASONS,
  SHORT_REASON_LABELS,
  STATUSES,
  TARGET_LABELS,
  type DecisionRequest,
  type GroundCode,
  type ModerationAction,
  type ModerationAppeal,
  type ProtectedName,
  type ReportDetail,
  type ReportSummary,
} from "../moderation.types";
import { StatementOfReasonsView } from "./StatementOfReasonsView";

const SELECT_CLASS =
  "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2";
const PAGE_SIZE = 25;

function when(iso: string): string {
  return new Date(iso).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" });
}

/**
 * Admin: the moderation queue (risk-areas P5.5): reports with filters and a detail drawer (notes, assignment, the
 * decision form with a confirmation step for take-downs and suspensions), system flags, appeals and protected names.
 */
export function ModerationQueuePage() {
  return (
    <div className="mx-auto max-w-5xl space-y-6 px-4 py-8">
      <h1 className="font-display text-xl font-bold tracking-tight">Moderation</h1>
      <Tabs defaultValue="reports">
        <TabsList className="h-auto flex-wrap">
          <TabsTrigger value="reports" className="min-h-11">Reports</TabsTrigger>
          <TabsTrigger value="flags" className="min-h-11">Flags</TabsTrigger>
          <TabsTrigger value="appeals" className="min-h-11">Appeals</TabsTrigger>
          <TabsTrigger value="names" className="min-h-11">Protected names</TabsTrigger>
        </TabsList>
        <TabsContent value="reports"><ReportsTab /></TabsContent>
        <TabsContent value="flags"><FlagsTab /></TabsContent>
        <TabsContent value="appeals"><AppealsTab /></TabsContent>
        <TabsContent value="names"><ProtectedNamesTab /></TabsContent>
      </Tabs>
    </div>
  );
}

// ── Reports ──────────────────────────────────────────────────────────────────

function ReportsTab() {
  const [filters, setFilters] = useState<ReportFilters>({ status: "Open", page: 1, pageSize: PAGE_SIZE });
  const [selected, setSelected] = useState<string | null>(null);
  const { data, isLoading, isError, refetch, isFetching } = useGetReportsQuery(filters);
  const set = (key: keyof ReportFilters) => (e: React.ChangeEvent<HTMLSelectElement>) =>
    setFilters((f) => ({ ...f, [key]: e.target.value || undefined, page: 1 }));
  const page = filters.page ?? 1;
  const pages = data ? Math.max(1, Math.ceil(data.totalCount / PAGE_SIZE)) : 1;

  const columns: ColumnDef<ReportSummary>[] = [
    {
      header: "Report",
      cell: (r) => (
        <button type="button" className="text-left underline-offset-2 hover:underline" onClick={() => setSelected(r.id)}>
          <span className="font-medium">{r.targetTitle ?? "(removed)"}</span>
          <span className="block text-xs text-muted-foreground">{TARGET_LABELS[r.targetType]}</span>
        </button>
      ),
    },
    { header: "Reason", cell: (r) => SHORT_REASON_LABELS[r.reason] },
    { header: "Priority", cell: (r) => (r.priority === "High" ? <span className="font-medium text-destructive-text">High</span> : "Normal") },
    { header: "Status", cell: (r) => r.status },
    { header: "Filed", cell: (r) => when(r.createdAt) },
  ];

  return (
    <div className="space-y-4 pt-4" data-tour="admin-moderation-reports">
      <div className="grid gap-3 sm:grid-cols-4">
        <FilterSelect id="f-status" label="Status" value={filters.status} onChange={set("status")} options={STATUSES.map((s) => [s, s])} />
        <FilterSelect id="f-reason" label="Reason" value={filters.reason} onChange={set("reason")} options={REPORT_REASONS.map((r) => [r, SHORT_REASON_LABELS[r]])} />
        <FilterSelect id="f-target" label="About" value={filters.targetType} onChange={set("targetType")}
          options={(["Track", "Release", "CreatorProfile"] as const).map((t) => [t, TARGET_LABELS[t]])} />
        <FilterSelect id="f-assignee" label="Assigned" value={filters.assignee} onChange={set("assignee")} options={[["me", "To me"], ["unassigned", "Unassigned"]]} />
      </div>
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading reports…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">The reports could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && data.items.length === 0 && (
        <ResourceEmptyState icon={<Inbox className="h-10 w-10" />} heading="No reports" body="Nothing matches these filters." />
      )}
      {data && data.items.length > 0 && (
        <>
          <DataTable columns={columns} data={data.items} keyExtractor={(r) => r.id} />
          <nav aria-label="Report pages" className="flex items-center justify-between text-sm">
            <span>{data.totalCount} reports · page {page} of {pages}</span>
            <span className="flex gap-2">
              <Button variant="outline" className="min-h-11" disabled={page <= 1 || isFetching} onClick={() => setFilters((f) => ({ ...f, page: page - 1 }))}>Previous</Button>
              <Button variant="outline" className="min-h-11" disabled={page >= pages || isFetching} onClick={() => setFilters((f) => ({ ...f, page: page + 1 }))}>Next</Button>
            </span>
          </nav>
        </>
      )}
      <Sheet open={selected !== null} onOpenChange={(open) => { if (!open) setSelected(null); }}>
        <SheetContent side="right" className="w-full overflow-y-auto sm:max-w-xl">
          {selected && <ReportDrawer id={selected} />}
        </SheetContent>
      </Sheet>
    </div>
  );
}

function FilterSelect({ id, label, value, onChange, options }: {
  id: string; label: string; value: string | undefined; onChange: (e: React.ChangeEvent<HTMLSelectElement>) => void; options: [string, string][];
}) {
  return (
    <div className="space-y-1">
      <Label htmlFor={id}>{label}</Label>
      <select id={id} className={SELECT_CLASS} value={value ?? ""} onChange={onChange}>
        <option value="">All</option>
        {options.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
      </select>
    </div>
  );
}

function ReportDrawer({ id }: { id: string }) {
  const { data: report, isLoading, isError, refetch } = useGetReportQuery(id);
  const [assign, assignState] = useAssignReportMutation();

  if (isLoading) return <p className="text-sm text-muted-foreground" role="status">Loading the report…</p>;
  if (isError || !report) {
    return (
      <div role="alert" className="space-y-2 text-sm">
        <p className="text-destructive-text">The report could not be loaded.</p>
        <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
      </div>
    );
  }
  const closed = report.status === "Actioned" || report.status === "Dismissed";

  return (
    <div className="space-y-5">
      <SheetHeader>
        <SheetTitle>{SHORT_REASON_LABELS[report.reason]} report</SheetTitle>
        <SheetDescription>Filed {when(report.createdAt)} · {report.status} · {report.priority} priority</SheetDescription>
      </SheetHeader>

      <section aria-label="Reported content" className="space-y-1 text-sm">
        {report.target ? (
          <>
            <p className="font-medium">
              {TARGET_LABELS[report.target.type]}: {report.target.publicPath
                ? <Link to={report.target.publicPath} className="underline" target="_blank" rel="noreferrer">{report.target.title}</Link>
                : report.target.title}
            </p>
            <p className="text-muted-foreground">Status now: {report.target.status}{report.target.creatorName && <> · by {report.target.creatorName}</>}</p>
          </>
        ) : <p className="text-muted-foreground">The reported content no longer exists.</p>}
        {report.otherOpenReportsOnTarget > 0 && <p>{report.otherOpenReportsOnTarget} other open report(s) on the same content.</p>}
      </section>

      <section aria-label="Report details" className="space-y-1 text-sm">
        <p className="whitespace-pre-line">{report.explanationText}</p>
        {report.claimedWorkUrl && <p>Claimed original: <span className="break-all font-mono text-xs">{report.claimedWorkUrl}</span> (not opened by the server)</p>}
        {report.impersonatedPartyName && <p>Impersonated: {report.impersonatedPartyName}</p>}
        <p className="text-muted-foreground">
          Reporter: {report.reporterName ?? (report.reporterUserId ? "a signed-in listener" : "anonymous")}
          {report.reporterEmail && <> · {report.reporterEmail}</>}
          {report.goodFaithConfirmed && <> · good-faith statement given</>}
        </p>
      </section>

      <div className="flex gap-2">
        {report.assignedAdminId
          ? <Button variant="outline" className="min-h-11" disabled={assignState.isLoading} onClick={() => void assign({ id, unassign: true })}>Unassign</Button>
          : <Button variant="outline" className="min-h-11" disabled={assignState.isLoading} onClick={() => void assign({ id })}>Assign to me</Button>}
      </div>

      <NotesSection report={report} />

      {report.decisions.map((d) => (
        <section key={d.id} aria-label="Decision" className="space-y-2 rounded-md border p-3">
          <h3 className="text-sm font-semibold">Decision</h3>
          <StatementOfReasonsView statement={d.statement} />
        </section>
      ))}
      {!closed && report.target && <DecisionForm reportId={id} targetType={report.target.type} targetTitle={report.target.title} />}
    </div>
  );
}

function NotesSection({ report }: { report: ReportDetail }) {
  const [text, setText] = useState("");
  const [addNote, state] = useAddNoteMutation();
  async function onAdd(e: React.FormEvent) {
    e.preventDefault();
    if (!text.trim()) return;
    const result = await addNote({ id: report.id, text: text.trim() });
    if (!("error" in result)) setText("");
  }
  return (
    <section aria-label="Internal notes" className="space-y-2">
      <h3 className="text-sm font-semibold">Internal notes</h3>
      {report.notes.length === 0 ? <p className="text-sm text-muted-foreground">No notes yet.</p> : (
        <ul className="space-y-1 text-sm">
          {report.notes.map((n) => <li key={n.id}><span className="text-xs text-muted-foreground">{when(n.createdAt)}</span> {n.text}</li>)}
        </ul>
      )}
      <form onSubmit={onAdd} className="flex flex-col gap-2 sm:flex-row sm:items-end" noValidate>
        <div className="flex-1 space-y-1">
          <Label htmlFor="note-text">Add a note (admins only)</Label>
          <Input id="note-text" value={text} maxLength={2000} onChange={(e) => setText(e.target.value)} />
        </div>
        <Button type="submit" className="min-h-11" disabled={state.isLoading || !text.trim()}>Add note</Button>
      </form>
    </section>
  );
}

function DecisionForm({ reportId, targetType, targetTitle }: { reportId: string; targetType: keyof typeof ACTIONS_FOR; targetTitle: string }) {
  const actions = ACTIONS_FOR[targetType];
  const [action, setAction] = useState<ModerationAction>(actions[0]);
  const [ground, setGround] = useState<GroundCode>("Other");
  const [facts, setFacts] = useState("");
  const [strike, setStrike] = useState(false);
  const [confirming, setConfirming] = useState<DecisionRequest | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const [decide, state] = useDecideOnReportMutation();

  async function send(body: DecisionRequest) {
    setAnnouncement("");
    const result = await decide({ id: reportId, body });
    if (!("error" in result)) setAnnouncement(`Decision recorded: ${ACTION_LABELS[body.action]}.`);
  }

  function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!facts.trim()) return;
    const body: DecisionRequest = { action, groundCode: ground, factsAndCircumstances: facts.trim(), countsAsStrike: strike && action !== "Dismiss" };
    if (CONFIRM_ACTIONS.includes(action)) setConfirming(body);
    else void send(body);
  }

  return (
    <section aria-label="Decide" className="space-y-3" data-tour="admin-moderation-decision">
      <h3 className="text-sm font-semibold">Decide</h3>
      <form onSubmit={onSubmit} className="space-y-3" noValidate>
        <div className="grid gap-3 sm:grid-cols-2">
          <div className="space-y-1">
            <Label htmlFor="decision-action">Action</Label>
            <select id="decision-action" className={SELECT_CLASS} value={action} onChange={(e) => setAction(e.target.value as ModerationAction)}>
              {actions.map((a) => <option key={a} value={a}>{ACTION_LABELS[a]}</option>)}
            </select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="decision-ground">Ground</Label>
            <select id="decision-ground" className={SELECT_CLASS} value={ground} onChange={(e) => setGround(e.target.value as GroundCode)}>
              {GROUNDS.map((g) => <option key={g} value={g}>{GROUND_LABELS[g]}</option>)}
            </select>
          </div>
        </div>
        <div className="space-y-1">
          <Label htmlFor="decision-facts">Facts and circumstances (the creator sees this)</Label>
          <Textarea id="decision-facts" rows={4} maxLength={4000} value={facts} onChange={(e) => setFacts(e.target.value)} />
        </div>
        {action !== "Dismiss" && (
          <div className="flex items-center gap-2">
            <input id="decision-strike" type="checkbox" className="h-4 w-4" checked={strike} onChange={(e) => setStrike(e.target.checked)} />
            <Label htmlFor="decision-strike" className="font-normal">Counts as a strike</Label>
          </div>
        )}
        {state.error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(state.error, "The decision could not be recorded.")}</p>}
        <Button type="submit" className="min-h-11" disabled={state.isLoading || !facts.trim()}>
          {state.isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
          Record decision
        </Button>
      </form>
      <LiveAnnouncement message={announcement} />
      <AlertDialog open={confirming !== null} onOpenChange={(open) => { if (!open) setConfirming(null); }}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {confirming?.action === "Suspend" ? "Suspend this creator?" : confirming?.action === "Dismiss" ? "Dismiss this report?" : `Take down "${targetTitle}"?`}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {confirming?.action === "Suspend"
                ? "Everything they published disappears from SynthCrate at once and they can't upload. They are told why and can appeal."
                : confirming?.action === "Dismiss"
                  ? "The report is closed with no action and can't be reopened. The reporter is told it was reviewed."
                  : "It disappears from SynthCrate at once and its page answers that it was removed. The creator is told why and can appeal."}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction onClick={() => { if (confirming) void send(confirming); setConfirming(null); }}>
              {confirming?.action === "Suspend" ? "Suspend" : confirming?.action === "Dismiss" ? "Dismiss" : "Take down"}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </section>
  );
}

// ── Flags ────────────────────────────────────────────────────────────────────

function FlagsTab() {
  const { data, isLoading, isError, refetch } = useGetFlagsQuery("Open");
  const [resolve, state] = useResolveFlagMutation();
  const [announcement, setAnnouncement] = useState("");
  async function onResolve(id: string) {
    setAnnouncement("");
    const result = await resolve(id);
    setAnnouncement("error" in result ? "The flag could not be resolved." : "Flag resolved.");
  }
  return (
    <div className="space-y-3 pt-4">
      <p className="text-sm text-muted-foreground">Signals the system raised. A flag never acts on its own; resolve it once you have looked.</p>
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading flags…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">The flags could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && data.length === 0 && <ResourceEmptyState icon={<Flag className="h-10 w-10" />} heading="No open flags" body="Nothing needs a look." />}
      {data && data.length > 0 && (
        <ul className="divide-y rounded-md border">
          {data.map((f) => (
            <li key={f.id} className="flex items-start justify-between gap-3 p-3 text-sm">
              <span>
                <span className="font-medium">{flagTypeLabel(f.type)}</span> · {f.targetType} <span className="font-mono text-xs">{f.targetId}</span>
                <span className="block text-muted-foreground">{f.detail}</span>
                {f.targetType === "Track" && (
                  <Link to={`/platform/ai-detection?trackId=${f.targetId}`} className="inline-flex min-h-11 items-center text-link underline underline-offset-2">
                    Open AI scan
                  </Link>
                )}
              </span>
              <Button variant="outline" className="min-h-11" disabled={state.isLoading} onClick={() => void onResolve(f.id)}>Resolve</Button>
            </li>
          ))}
        </ul>
      )}
      <LiveAnnouncement message={announcement} />
    </div>
  );
}

// ── Appeals ──────────────────────────────────────────────────────────────────

function AppealsTab() {
  const { data, isLoading, isError, refetch } = useGetAppealsQuery("Pending");
  const [announcement, setAnnouncement] = useState("");
  return (
    <div className="space-y-3 pt-4" data-tour="admin-moderation-appeals">
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading appeals…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">The appeals could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && data.length === 0 && <ResourceEmptyState icon={<Scale className="h-10 w-10" />} heading="No pending appeals" body="Creators' appeals appear here." />}
      {data?.map((a) => <AppealCard key={a.id} appeal={a} onDecided={setAnnouncement} />)}
      <LiveAnnouncement message={announcement} />
    </div>
  );
}

function AppealCard({ appeal, onDecided }: { appeal: ModerationAppeal; onDecided: (message: string) => void }) {
  const [note, setNote] = useState("");
  const [confirmUphold, setConfirmUphold] = useState(false);
  const [decideAppeal, state] = useDecideAppealMutation();
  async function decide(args: { id: string; upheld: boolean; outcomeNote?: string }) {
    const result = await decideAppeal(args);
    if (!("error" in result)) onDecided(args.upheld ? "Appeal upheld: the content is restored." : "Appeal rejected: the decision stands.");
  }
  const noteId = `appeal-note-${appeal.id}`;
  return (
    <Card>
      <CardContent className="space-y-3 pt-6">
        <StatementOfReasonsView statement={appeal.decision.statement} />
        <div className="rounded-md bg-muted/40 p-3 text-sm">
          <p className="text-xs text-muted-foreground">Appeal sent {when(appeal.appealedAt)}</p>
          <p className="whitespace-pre-line">{appeal.appealText}</p>
        </div>
        <div className="space-y-1">
          <Label htmlFor={noteId}>Note to the creator (optional)</Label>
          <Textarea id={noteId} rows={2} maxLength={2000} value={note} onChange={(e) => setNote(e.target.value)} />
        </div>
        {state.error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(state.error, "The appeal could not be decided.")}</p>}
        <div className="flex gap-2">
          <Button className="min-h-11" disabled={state.isLoading} onClick={() => setConfirmUphold(true)}>Uphold and restore</Button>
          <Button variant="outline" className="min-h-11" disabled={state.isLoading}
            onClick={() => void decide({ id: appeal.id, upheld: false, outcomeNote: note.trim() || undefined })}>Reject</Button>
        </div>
      </CardContent>
      <AlertDialog open={confirmUphold} onOpenChange={setConfirmUphold}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Uphold the appeal?</AlertDialogTitle>
            <AlertDialogDescription>The decision is reversed and the content goes back to exactly how it was before it. The creator is told.</AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction onClick={() => void decide({ id: appeal.id, upheld: true, outcomeNote: note.trim() || undefined })}>Uphold</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </Card>
  );
}

// ── Protected names ──────────────────────────────────────────────────────────

function ProtectedNamesTab() {
  const { data, isLoading, isError, refetch } = useGetProtectedNamesQuery();
  const [add, addState] = useAddProtectedNameMutation();
  const [remove, removeState] = useRemoveProtectedNameMutation();
  const [name, setName] = useState("");
  const [pending, setPending] = useState<ProtectedName | null>(null);
  const [announcement, setAnnouncement] = useState("");

  async function onAdd(e: React.FormEvent) {
    e.preventDefault();
    if (!name.trim()) return;
    setAnnouncement("");
    const result = await add(name.trim());
    if (!("error" in result)) {
      setAnnouncement(`${name.trim()} is now protected.`);
      setName("");
    }
  }

  async function onRemove(n: ProtectedName) {
    setAnnouncement("");
    const result = await remove(n.id);
    if (!("error" in result)) setAnnouncement(`${n.displayName} is no longer protected.`);
  }

  return (
    <div className="space-y-3 pt-4">
      <p className="text-sm text-muted-foreground">
        A creator whose name matches one of these (ignoring case, accents and punctuation) raises a flag. Nothing is blocked.
      </p>
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading names…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">The protected names could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && data.length === 0 && <ResourceEmptyState icon={<ShieldAlert className="h-10 w-10" />} heading="No protected names" body="Add the first one below." />}
      {data && data.length > 0 && (
        <ul className="divide-y rounded-md border">
          {data.map((n) => (
            <li key={n.id} className="flex items-center justify-between gap-2 p-3 text-sm">
              <span>{n.displayName}</span>
              <Button variant="outline" className="min-h-11" disabled={removeState.isLoading} onClick={() => setPending(n)}>Remove</Button>
            </li>
          ))}
        </ul>
      )}
      <form onSubmit={onAdd} className="flex flex-col gap-2 sm:flex-row sm:items-end" noValidate>
        <div className="flex-1 space-y-1">
          <Label htmlFor="protected-name">Protect a name</Label>
          <Input id="protected-name" value={name} maxLength={200} onChange={(e) => setName(e.target.value)} />
        </div>
        <Button type="submit" className="min-h-11" disabled={addState.isLoading || !name.trim()}>Add</Button>
      </form>
      {addState.error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(addState.error, "The name could not be added.")}</p>}
      <LiveAnnouncement message={announcement} />
      <AlertDialog open={pending !== null} onOpenChange={(open) => { if (!open) setPending(null); }}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Stop protecting {pending?.displayName}?</AlertDialogTitle>
            <AlertDialogDescription>New creators with this name will no longer raise a flag. Existing flags stay.</AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Keep it</AlertDialogCancel>
            <AlertDialogAction onClick={() => { if (pending) void onRemove(pending); setPending(null); }}>Remove</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}
