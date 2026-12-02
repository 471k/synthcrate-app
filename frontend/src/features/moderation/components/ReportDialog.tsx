import { useState } from "react";
import { zodResolver } from "@hookform/resolvers/zod";
import { Flag, Loader2 } from "lucide-react";
import { useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { Button } from "@/shared/components/ui/button";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
import { Textarea } from "@/shared/components/ui/textarea";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/shared/components/ui/dialog";
import { apiErrorMessage } from "@/features/tracks/tracksApi";
import { useFileReportMutation } from "../moderationApi";
import { NEEDS_CONTACT, REASON_LABELS, REPORT_REASONS, type ReportReason, type TargetType } from "../moderation.types";

const SELECT_CLASS =
  "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2";

const schema = z
  .object({
    reason: z.enum(["Impersonation", "RightsClaim", "HatefulContent", "Spam", "Other"], { message: "Choose a reason." }),
    explanationText: z.string().trim().min(1, "Tell us what is wrong.").max(2000, "Keep it under 2,000 characters."),
    reporterName: z.string().max(200),
    reporterEmail: z.string().max(320),
    goodFaithConfirmed: z.boolean(),
    claimedWorkUrl: z.string().max(2000),
    impersonatedPartyName: z.string().max(200),
    website: z.string(),
  })
  .superRefine((v, ctx) => {
    if (!NEEDS_CONTACT.includes(v.reason)) return;
    if (!v.reporterName.trim()) ctx.addIssue({ code: "custom", path: ["reporterName"], message: "Enter your name." });
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v.reporterEmail.trim()))
      ctx.addIssue({ code: "custom", path: ["reporterEmail"], message: "Enter an email address we can reply to." });
    if (!v.goodFaithConfirmed) ctx.addIssue({ code: "custom", path: ["goodFaithConfirmed"], message: "Confirm the statement to send this report." });
    if (v.claimedWorkUrl.trim() && !/^https?:\/\/\S+$/i.test(v.claimedWorkUrl.trim()))
      ctx.addIssue({ code: "custom", path: ["claimedWorkUrl"], message: "Enter the full address, starting with https://." });
  });

type FormValues = z.infer<typeof schema>;

const DEFAULTS: FormValues = {
  reason: "Spam",
  explanationText: "",
  reporterName: "",
  reporterEmail: "",
  goodFaithConfirmed: false,
  claimedWorkUrl: "",
  impersonatedPartyName: "",
  website: "",
};

/**
 * Report content (risk-areas P5.5). Anyone can report, signed in or not. A rights claim or an impersonation report
 * asks for a name, an email and a good-faith statement. The hidden "website" field is a honeypot for bots: it is
 * invisible, out of the tab order and hidden from assistive technology.
 */
export function ReportDialog({ targetType, targetId, targetTitle, open: openProp, onOpenChange: onOpenChangeProp, showTrigger = true, onCloseAutoFocus }: {
  targetType: TargetType;
  targetId: string;
  targetTitle: string;
  /** D24: controlled when given (a track row's actions menu opens it); otherwise the dialog keeps its own state. */
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
  /** False when something else opens the dialog; the track page keeps its "Report" button and tour anchor. */
  showTrigger?: boolean;
  onCloseAutoFocus?: (event: Event) => void;
}) {
  const [ownOpen, setOwnOpen] = useState(false);
  const open = openProp ?? ownOpen;
  const [sent, setSent] = useState(false);
  const [fileReport, state] = useFileReportMutation();
  const {
    register,
    handleSubmit,
    control,
    reset,
    formState: { errors },
  } = useForm<FormValues>({ resolver: zodResolver(schema), defaultValues: DEFAULTS });
  const reason = useWatch({ control, name: "reason" }) as ReportReason;
  const needsContact = NEEDS_CONTACT.includes(reason);

  async function onSubmit(values: FormValues) {
    const result = await fileReport({
      targetType,
      targetId,
      reason: values.reason,
      explanationText: values.explanationText.trim(),
      reporterName: values.reporterName.trim() || undefined,
      reporterEmail: values.reporterEmail.trim() || undefined,
      goodFaithConfirmed: values.goodFaithConfirmed,
      claimedWorkUrl: values.claimedWorkUrl.trim() || undefined,
      impersonatedPartyName: values.impersonatedPartyName.trim() || undefined,
      website: values.website || undefined,
    });
    if (!("error" in result)) setSent(true);
  }

  function onOpenChange(next: boolean) {
    if (openProp === undefined) setOwnOpen(next);
    onOpenChangeProp?.(next);
    if (!next) {
      setSent(false);
      reset(DEFAULTS);
      state.reset();
    }
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      {showTrigger && (
        <DialogTrigger asChild>
          <Button variant="ghost" className="min-h-11 text-muted-foreground" data-tour="listener-report-button">
            <Flag className="mr-2 h-4 w-4" aria-hidden="true" /> Report
          </Button>
        </DialogTrigger>
      )}
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-lg" onCloseAutoFocus={onCloseAutoFocus}>
        <DialogHeader>
          <DialogTitle>Report &ldquo;{targetTitle}&rdquo;</DialogTitle>
          <DialogDescription>Our team reviews every report. The creator never sees who reported them.</DialogDescription>
        </DialogHeader>

        {sent ? (
          <div role="status" className="space-y-3 text-sm">
            <p className="font-medium">Thanks, your report was sent.</p>
            <p className="text-muted-foreground">
              {needsContact ? "We'll email you when we've reviewed it." : "We'll review it. Nothing else is needed from you."}
            </p>
            <DialogFooter>
              <Button className="min-h-11" onClick={() => onOpenChange(false)}>Close</Button>
            </DialogFooter>
          </div>
        ) : (
          <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
            <div className="space-y-1.5">
              <Label htmlFor="report-reason">What is wrong?</Label>
              <select id="report-reason" className={SELECT_CLASS} {...register("reason")}>
                {REPORT_REASONS.map((r) => (
                  <option key={r} value={r}>{REASON_LABELS[r]}</option>
                ))}
              </select>
            </div>

            <div className="space-y-1.5">
              <Label htmlFor="report-explanation">Details</Label>
              <Textarea
                id="report-explanation"
                rows={4}
                maxLength={2000}
                aria-invalid={!!errors.explanationText}
                aria-describedby={errors.explanationText ? "report-explanation-error" : undefined}
                {...register("explanationText")}
              />
              {errors.explanationText && <p id="report-explanation-error" className="text-sm text-destructive-text">{errors.explanationText.message}</p>}
            </div>

            {needsContact && (
              <fieldset className="space-y-3 rounded-md border p-3">
                <legend className="px-1 text-sm font-medium">Your details (shared only with the SynthCrate team)</legend>
                <div className="space-y-1.5">
                  <Label htmlFor="report-name">Your name</Label>
                  <Input id="report-name" autoComplete="name" aria-invalid={!!errors.reporterName}
                    aria-describedby={errors.reporterName ? "report-name-error" : undefined} {...register("reporterName")} />
                  {errors.reporterName && <p id="report-name-error" className="text-sm text-destructive-text">{errors.reporterName.message}</p>}
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="report-email">Your email</Label>
                  <Input id="report-email" type="email" autoComplete="email" aria-invalid={!!errors.reporterEmail}
                    aria-describedby={errors.reporterEmail ? "report-email-error" : undefined} {...register("reporterEmail")} />
                  {errors.reporterEmail && <p id="report-email-error" className="text-sm text-destructive-text">{errors.reporterEmail.message}</p>}
                </div>
                {reason === "RightsClaim" && (
                  <div className="space-y-1.5">
                    <Label htmlFor="report-work-url">Link to your original work (optional)</Label>
                    <Input id="report-work-url" type="url" inputMode="url" aria-invalid={!!errors.claimedWorkUrl}
                      aria-describedby={errors.claimedWorkUrl ? "report-work-url-error" : undefined} {...register("claimedWorkUrl")} />
                    {errors.claimedWorkUrl && <p id="report-work-url-error" className="text-sm text-destructive-text">{errors.claimedWorkUrl.message}</p>}
                  </div>
                )}
                {reason === "Impersonation" && (
                  <div className="space-y-1.5">
                    <Label htmlFor="report-impersonated">Who is being impersonated?</Label>
                    <Input id="report-impersonated" {...register("impersonatedPartyName")} />
                  </div>
                )}
                <div className="flex items-start gap-2">
                  <input id="report-good-faith" type="checkbox" className="mt-1 h-4 w-4" aria-invalid={!!errors.goodFaithConfirmed}
                    aria-describedby={errors.goodFaithConfirmed ? "report-good-faith-error" : undefined} {...register("goodFaithConfirmed")} />
                  <Label htmlFor="report-good-faith" className="font-normal leading-snug">
                    I believe in good faith that this report is accurate and complete. [PLACEHOLDER: Legal wording pending]
                  </Label>
                </div>
                {errors.goodFaithConfirmed && <p id="report-good-faith-error" className="text-sm text-destructive-text">{errors.goodFaithConfirmed.message}</p>}
              </fieldset>
            )}

            {/* Honeypot: people never see or reach this field; bots that fill it are discarded server-side. */}
            <div aria-hidden="true" className="absolute left-[-10000px] top-auto h-px w-px overflow-hidden">
              <label htmlFor="report-website">Website</label>
              <input id="report-website" type="text" tabIndex={-1} autoComplete="off" {...register("website")} />
            </div>

            {state.error && (
              <p className="text-sm text-destructive-text" role="alert">
                {apiErrorMessage(state.error, "Your report could not be sent. Try again in a moment.")}
              </p>
            )}
            <DialogFooter>
              <Button type="button" variant="outline" className="min-h-11" onClick={() => onOpenChange(false)}>Cancel</Button>
              <Button type="submit" className="min-h-11" disabled={state.isLoading}>
                {state.isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
                Send report
              </Button>
            </DialogFooter>
          </form>
        )}
      </DialogContent>
    </Dialog>
  );
}
