import type { PublicAiDetection } from "../tracks.types";

/** The Help article behind "What this means": the user manual's anchor, which needs no account (public pages have no Help menu). */
export const AI_DETECTION_HELP_HREF = "/user-manual/index.html#listener-ai-detection-score";

function formatDate(iso: string): string {
  return new Date(iso).toLocaleDateString(undefined, { day: "numeric", month: "short", year: "numeric" });
}

function formatLength(seconds: number): string {
  const s = Math.round(seconds);
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, "0")}`;
}

function HelpLink() {
  return (
    <a href={AI_DETECTION_HELP_HREF} className="inline-flex min-h-11 items-center text-link underline underline-offset-2">
      What this means
    </a>
  );
}

/**
 * The meter: colour plus the number in text, never colour alone (`role="meter"` with its value and name). Its fill is the
 * text colour (D64): green would read as "good", and blue and orange belong to the five lines.
 */
function InvolvementMeter({ percent }: { percent: number }) {
  return (
    <div
      role="meter"
      aria-valuenow={percent}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-label={`AI involvement ${percent} percent`}
      className="h-3 w-full overflow-hidden rounded-full border bg-muted"
    >
      {/* A runtime percentage, which Tailwind classes can't express (the same exception as BillingPage's bar). */}
      <div className="h-full rounded-full bg-foreground" style={{ width: `${percent}%` }} />
    </div>
  );
}

/** The scan summary line for a scored result: the stems that were split, as "Vocals: n% AI · Instrumental: n% AI". */
function stemLine(detection: PublicAiDetection): string | null {
  const parts: string[] = [];
  if (detection.vocalsAiPercent !== null) parts.push(`Vocals: ${detection.vocalsAiPercent}% AI`);
  if (detection.instrumentalAiPercent !== null) parts.push(`Instrumental: ${detection.instrumentalAiPercent}% AI`);
  return parts.length > 0 ? parts.join(" · ") : null;
}

/**
 * The public AI detection panel on a track page (AI detection P5.1, AD2): an automated estimate by SH Labs, shown as
 * "AI involvement" (the share of 10-second sections that scored as AI, AD5). Four states: scored, inconclusive (the
 * detector wasn't confident enough), not scanned yet, and under review (an admin hid the score). It loads with the
 * track query, so it has no loading state of its own. Strings are final until Marketing says otherwise (O8).
 */
export function AiDetectionPanel({ detection }: { detection: PublicAiDetection }) {
  if (detection.state !== "Scored" || detection.aiInvolvementPercent === null) {
    const line =
      detection.state === "Hidden"
        ? "AI detection: the score for this track is under review."
        : detection.state === "Inconclusive"
          ? "AI detection: inconclusive. The detector wasn't confident enough to give a number."
          : "AI detection: not scanned yet.";
    return (
      <section aria-label="AI detection" className="space-y-1 rounded-md border p-4 text-sm" data-tour="listener-ai-score">
        <p>{line}</p>
        <p className="text-xs"><HelpLink /></p>
      </section>
    );
  }

  const percent = detection.aiInvolvementPercent;
  const stems = stemLine(detection);
  const partial = detection.partialAnalysis && detection.analyzedSeconds !== null ? `, based on the first ${formatLength(detection.analyzedSeconds)}` : "";
  return (
    <section aria-labelledby="ai-detection-heading" className="space-y-3 rounded-md border p-4" data-tour="listener-ai-score">
      <h2 id="ai-detection-heading" className="text-sm font-semibold">AI detection</h2>
      <p className="text-2xl font-semibold tabular-nums">{percent}% AI involvement</p>
      <InvolvementMeter percent={percent} />
      <ul className="space-y-0.5 text-sm">
        {detection.verdict && <li>Verdict: {detection.verdict}</li>}
        {detection.likelyGenerator && <li>Likely generator: {detection.likelyGenerator}</li>}
        {stems && <li>{stems}</li>}
      </ul>
      <p className="text-xs text-muted-foreground">
        Automated estimate by SH Labs{detection.scannedAt ? `, scanned ${formatDate(detection.scannedAt)}` : ""}{partial}. It can be wrong.
      </p>
      <p className="text-xs"><HelpLink /></p>
    </section>
  );
}

/** The state line for a result with no number (LD1): what the listener reads under "Detected". */
const STATE_LINES: Record<Exclude<PublicAiDetection["state"], "Scored">, string> = {
  Inconclusive: "Inconclusive. The detector wasn't confident enough to give a number.",
  NotScanned: "Not scanned yet.",
  Hidden: "The score for this track is under review.",
  // PD67: the detector said human-made; never shown as a verdict, only as a moderation state.
  UnderReview: "Detection under review.",
  Reviewed: "Reviewed: the creator's declaration stands.",
};

/**
 * The "Detected" part of the track page's origin block (D39 LD1, LD2): the state line first, then the details, and
 * always the note that it is an automated estimate that can be wrong. Carries the listener tour's AI score anchor.
 * No "agrees / disagrees" judgement against the declaration is computed (O4).
 */
export function DetectedPart({ detection, headingId }: { detection: PublicAiDetection; headingId: string }) {
  const scored = detection.state === "Scored" && detection.aiInvolvementPercent !== null;
  const stems = scored ? stemLine(detection) : null;
  const partial = scored && detection.partialAnalysis && detection.analyzedSeconds !== null ? `, based on the first ${formatLength(detection.analyzedSeconds)}` : "";
  const scanned = detection.scannedAt ? `, scanned ${formatDate(detection.scannedAt)}` : "";
  return (
    <div role="group" aria-labelledby={headingId} className="space-y-2" data-tour="listener-ai-score">
      <h3 id={headingId} className="text-base font-semibold">Detected</h3>
      {scored && detection.aiInvolvementPercent !== null ? (
        <>
          <p className="text-lg font-semibold tabular-nums">{detection.aiInvolvementPercent}% AI involvement</p>
          <InvolvementMeter percent={detection.aiInvolvementPercent} />
          <ul className="space-y-0.5 text-sm">
            {detection.verdict && <li>Verdict: {detection.verdict}</li>}
            {detection.likelyGenerator && <li>Likely generator: {detection.likelyGenerator}</li>}
            {stems && <li>{stems}</li>}
          </ul>
        </>
      ) : (
        <p className="text-sm">{STATE_LINES[detection.state === "Scored" ? "Inconclusive" : detection.state]}</p>
      )}
      <p className="text-xs text-muted-foreground">
        Automated estimate by SH Labs{scanned}{partial}. It can be wrong.
      </p>
      <p className="text-xs"><HelpLink /></p>
    </div>
  );
}
