import { Fragment, useState } from "react";
import { zodResolver } from "@hookform/resolvers/zod";
import { Loader2 } from "lucide-react";
import { useForm, useWatch, type FieldErrors } from "react-hook-form";
import { z } from "zod";
import { Button } from "@/shared/components/ui/button";
import { suspendedButtonProps, suspendedFieldProps } from "@/features/artists/suspendedCreator";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
import { Textarea } from "@/shared/components/ui/textarea";
import { FormErrorSummary, type FormErrorItem } from "@/shared/components/FormErrorSummary";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import {
  apiErrorMessage,
  useGetAiGeneratorsQuery,
  useGetTrackProvenanceQuery,
  useSaveTrackProvenanceMutation,
} from "../tracksApi";
import {
  CHANNEL_LABELS,
  CHANNEL_ORDER,
  CLASSIFICATION_LABELS,
  MESSAGES,
  ORIGIN_LABELS,
  ORIGIN_ORDER,
  PART_LABELS,
  PART_ORDER,
  PART_SHORT_LABELS,
  classifyParts,
  isAiOrigin,
  type PartOrigins,
} from "../provenanceParts";
import { ProvenanceLine } from "./ProvenanceLine";
import type { CreatorTrackProvenance, DownloadChannel, PartOrigin, ProvenancePart } from "../tracks.types";

const SELECT_CLASS =
  "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2";

const partSchema = z.object({
  origin: z.union([z.enum(["AiGenerated", "AiAssisted", "Human", "NotApplicable"]), z.literal("")])
    .refine((v) => v.length > 0, "Choose how this part was made."),
  toolName: z.string().max(100, "At most 100 characters."),
});

// Mirrors SaveTrackProvenanceValidator: the entity's "Other needs a name" rule and ProvenanceRules (PV2), with the
// API's messages. A tool name is only kept for AI origins (its field is hidden otherwise), so the tool-name rule
// never fires here; the API still enforces it.
function buildSchema(otherIds: Set<string>) {
  return z
    .object({
      generatorId: z.string().min(1, "Choose the AI generator you used."),
      generatorVersion: z.string().trim().min(1, "Enter the generator's version, or \"unknown\".").max(64, "At most 64 characters."),
      otherGeneratorName: z.string().max(100, "At most 100 characters."),
      generatorPlan: z.string().trim().min(1, MESSAGES.planRequired).max(64, "At most 64 characters."),
      downloadChannel: z.union([z.enum(["GeneratorWebsite", "GeneratorApp", "GeneratorApi", "ThirdPartyTool", "Other"]), z.literal("")])
        .refine((v) => v.length > 0, MESSAGES.channelRequired),
      parts: z.object({
        Composition: partSchema,
        Lyrics: partSchema,
        Vocals: partSchema,
        Instrumentation: partSchema,
        PostProduction: partSchema,
      }),
      /** Not a field: carries the AI-only rule (PD38), which belongs to the whole group. */
      partsGroup: z.string().optional(),
      disclosureText: z.string().max(1000, "At most 1000 characters."),
      attested: z.boolean().refine((v) => v, "Accept the attestation to save."),
    })
    .refine((v) => !otherIds.has(v.generatorId) || v.otherGeneratorName.trim().length > 0, {
      path: ["otherGeneratorName"],
      message: "You chose \"Other\", so enter the name of the tool you used.",
    })
    .superRefine((v, ctx) => {
      const o = v.parts;
      if (o.Composition.origin === "NotApplicable")
        ctx.addIssue({ code: "custom", path: ["parts", "Composition", "origin"], message: MESSAGES.compositionRequired });
      if (o.Lyrics.origin !== "NotApplicable" && o.Vocals.origin === "NotApplicable")
        ctx.addIssue({ code: "custom", path: ["parts", "Lyrics", "origin"], message: MESSAGES.lyricsNeedVocals });
      if (o.Instrumentation.origin === "NotApplicable" && o.Vocals.origin === "NotApplicable")
        ctx.addIssue({ code: "custom", path: ["parts", "Instrumentation", "origin"], message: MESSAGES.instrumentsOrVocals });
      if (!PART_ORDER.some((part) => o[part].origin === "AiGenerated"))
        ctx.addIssue({ code: "custom", path: ["partsGroup"], message: MESSAGES.aiOnly });
    });
}

type FormValues = z.infer<ReturnType<typeof buildSchema>>;

const FIELD_LABELS: Record<string, { id: string; label: string }> = {
  generatorId: { id: "prov-generator", label: "AI generator" },
  generatorVersion: { id: "prov-version", label: "Version" },
  otherGeneratorName: { id: "prov-other", label: "Tool name" },
  generatorPlan: { id: "prov-plan", label: "Plan" },
  downloadChannel: { id: "prov-channel", label: "Where you downloaded it" },
  partsGroup: { id: "prov-part-Composition", label: "How each part was made" },
  disclosureText: { id: "prov-disclosure", label: "Anything else to disclose" },
  attested: { id: "prov-attest", label: "Attestation" },
};

const partFieldId = (part: ProvenancePart) => `prov-part-${part}`;
const toolFieldId = (part: ProvenancePart) => `prov-tool-${part}`;

function errorItems(errors: FieldErrors<FormValues>): FormErrorItem[] {
  const items: FormErrorItem[] = [];
  for (const [key, meta] of Object.entries(FIELD_LABELS)) {
    if (key === "attested" || key === "disclosureText") continue;
    const message = (errors as Record<string, { message?: unknown } | undefined>)[key]?.message;
    if (message) items.push({ fieldId: meta.id, label: meta.label, message: String(message) });
  }
  for (const part of PART_ORDER) {
    const e = errors.parts?.[part];
    if (e?.origin?.message) items.push({ fieldId: partFieldId(part), label: PART_LABELS[part], message: e.origin.message });
    if (e?.toolName?.message) items.push({ fieldId: toolFieldId(part), label: `${PART_LABELS[part]}: different tool`, message: e.toolName.message });
  }
  for (const key of ["disclosureText", "attested"] as const) {
    const message = errors[key]?.message;
    if (message) items.push({ fieldId: FIELD_LABELS[key].id, label: FIELD_LABELS[key].label, message: String(message) });
  }
  return items;
}

function defaultsFrom(data: CreatorTrackProvenance | undefined): FormValues {
  const p = data?.provenance;
  const saved = (part: ProvenancePart) => p?.parts.find((x) => x.part === part);
  const parts = Object.fromEntries(
    PART_ORDER.map((part) => [part, { origin: saved(part)?.origin ?? "", toolName: saved(part)?.toolName ?? "" }]),
  ) as FormValues["parts"];
  return {
    generatorId: p?.generatorId ?? "",
    generatorVersion: p?.generatorVersion ?? "",
    otherGeneratorName: p?.otherGeneratorName ?? "",
    generatorPlan: p?.generatorPlan ?? "",
    downloadChannel: p?.downloadChannel ?? "",
    parts,
    partsGroup: undefined,
    disclosureText: p?.disclosureText ?? "",
    attested: false,
  };
}

/** Loads what the form needs, then renders it once (so the defaults are the saved values). */
/** `suspended` (SF4, D29): every field and the save button are disabled and described by the suspended notice. */
/** `locked` (PD75): the track or its release is taken down: the fields show the saved answers, disabled, with no save button. */
export function ProvenanceForm({ trackId, suspended = false, locked = false, lockedNoticeId }: { trackId: string; suspended?: boolean; locked?: boolean; lockedNoticeId?: string }) {
  const provenance = useGetTrackProvenanceQuery(trackId);
  const generators = useGetAiGeneratorsQuery();

  if (provenance.isLoading || generators.isLoading) {
    return <p className="text-sm text-muted-foreground" role="status">Loading how this track was made…</p>;
  }
  if (provenance.isError || generators.isError || !provenance.data || !generators.data) {
    return (
      <div role="alert" className="space-y-2 text-sm">
        <p className="text-destructive-text">The AI provenance form could not be loaded.</p>
        <Button variant="outline" className="min-h-11" onClick={() => { void provenance.refetch(); void generators.refetch(); }}>
          Try again
        </Button>
      </div>
    );
  }
  if (generators.data.length === 0) {
    return (
      <p className="text-sm text-muted-foreground" role="status">
        No AI generators are on the list yet, so provenance can't be declared. Please contact support.
      </p>
    );
  }
  return <ProvenanceFormFields trackId={trackId} data={provenance.data} generators={generators.data} suspended={suspended} locked={locked} lockedNoticeId={lockedNoticeId} />;
}

/**
 * D58 (PD131): the five lines as listeners will see them, drawn from the same watched choices `LiveLabel` reads (no
 * state of its own). Decorative: `LiveLabel` stays the announced text and the selects the truth. A part with no choice
 * yet draws a faint rule. `seed` is the track's id, so the preview has the shapes the public rows will have.
 */
function LinesPreview({ origins, seed }: { origins: Record<ProvenancePart, PartOrigin | "">; seed: string }) {
  return (
    <div data-testid="provenance-lines-preview" aria-hidden="true"
      className="grid grid-cols-[auto_1fr] items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">
      {PART_ORDER.map((part, i) => (
        <Fragment key={part}>
          <span>{PART_SHORT_LABELS[part]}</span>
          <ProvenanceLine origin={origins[part] === "" ? null : origins[part]} seed={seed} index={i} pitch={12} width={160}
            className="h-3 w-40 text-foreground" />
        </Fragment>
      ))}
    </div>
  );
}

/** The label the current choices produce (AS1), shown live once every part has an origin. */
function LiveLabel({ origins }: { origins: Record<ProvenancePart, PartOrigin | ""> }) {
  const complete = PART_ORDER.every((part) => origins[part] !== "");
  return (
    <div className="space-y-1 rounded-md bg-muted/50 p-3 text-sm" aria-live="polite" data-testid="provenance-live-label">
      {complete ? (
        <p className="font-medium">
          This track will be labelled {CLASSIFICATION_LABELS[classifyParts(origins as PartOrigins)]}
        </p>
      ) : (
        <p className="text-muted-foreground">Say how each part was made to see the track's label.</p>
      )}
      <p className="text-xs text-muted-foreground">
        Fully AI when the composition, instruments and any vocals were made by AI. If a person made or helped with any
        of them, it's AI-assisted. Lyrics and mixing don't change the label.
      </p>
    </div>
  );
}

function ProvenanceFormFields({
  trackId,
  data,
  generators,
  suspended,
  locked,
  lockedNoticeId,
}: {
  trackId: string;
  data: CreatorTrackProvenance;
  generators: { id: string; name: string; isOther: boolean }[];
  suspended: boolean;
  locked: boolean;
  lockedNoticeId?: string;
}) {
  const otherIds = new Set(generators.filter((g) => g.isOther).map((g) => g.id));
  const [save, { isLoading, error }] = useSaveTrackProvenanceMutation();
  const [attempt, setAttempt] = useState(0);
  const [announcement, setAnnouncement] = useState("");
  const {
    register,
    handleSubmit,
    control,
    formState: { errors },
  } = useForm<FormValues>({ resolver: zodResolver(buildSchema(otherIds)), defaultValues: defaultsFrom(data) });

  const isOther = otherIds.has(useWatch({ control, name: "generatorId" }) ?? "");
  const watchedParts = useWatch({ control, name: "parts" });
  const origins = Object.fromEntries(PART_ORDER.map((part) => [part, watchedParts?.[part]?.origin ?? ""])) as Record<
    ProvenancePart,
    PartOrigin | ""
  >;
  const wording = data.currentAttestation;
  const items = errorItems(errors);

  async function onValid(values: FormValues) {
    setAnnouncement("");
    const result = await save({
      id: trackId,
      body: {
        generatorId: values.generatorId,
        generatorVersion: values.generatorVersion.trim(),
        otherGeneratorName: isOther ? values.otherGeneratorName.trim() : null,
        parts: PART_ORDER.map((part) => {
          const origin = values.parts[part].origin as PartOrigin;
          const tool = values.parts[part].toolName.trim();
          return { part, origin, toolName: isAiOrigin(origin) && tool ? tool : null };
        }),
        generatorPlan: values.generatorPlan.trim(),
        downloadChannel: values.downloadChannel as DownloadChannel,
        disclosureText: values.disclosureText.trim() || null,
        attestationVersion: wording.version,
        attested: values.attested,
      },
    });
    if (!("error" in result)) setAnnouncement("AI provenance saved.");
  }

  return (
    <form
      onSubmit={handleSubmit(onValid, () => setAttempt((a) => a + 1))}
      className="space-y-4"
      noValidate
      data-tour="creator-provenance-form"
      aria-labelledby="provenance-heading"
    >
      <h2 id="provenance-heading" className="text-base font-semibold">How this track was made</h2>
      <p className="text-sm text-muted-foreground">
        Required before publishing. Listeners see this on the track page.
      </p>
      {data.provenance && !data.attestationIsCurrent && (
        <p className="text-sm text-warning-text" role="status">
          The attestation wording has changed since you last accepted it. Read it and accept it again.
        </p>
      )}
      <FormErrorSummary items={items} attempt={attempt} />

      {/* SF4: a disabled fieldset disables every field inside it at once; it is described by the suspended notice. */}
      <fieldset className="m-0 min-w-0 space-y-4 border-0 p-0"
        {...(locked ? { disabled: true, "aria-describedby": lockedNoticeId } : suspendedFieldProps(suspended))}>

      <div className="space-y-1.5">
        <Label htmlFor="prov-generator">AI generator</Label>
        <select id="prov-generator" className={SELECT_CLASS} {...register("generatorId")} aria-invalid={!!errors.generatorId}>
          <option value="">Choose…</option>
          {generators.map((g) => (
            <option key={g.id} value={g.id}>{g.name}</option>
          ))}
        </select>
        {errors.generatorId && <p className="text-xs text-destructive-text">{errors.generatorId.message}</p>}
      </div>

      {isOther && (
        <div className="space-y-1.5">
          <Label htmlFor="prov-other">Tool name</Label>
          <Input id="prov-other" {...register("otherGeneratorName")} aria-invalid={!!errors.otherGeneratorName} />
          {errors.otherGeneratorName && <p className="text-xs text-destructive-text">{errors.otherGeneratorName.message}</p>}
        </div>
      )}

      <div className="space-y-1.5">
        <Label htmlFor="prov-version">Version</Label>
        <Input id="prov-version" placeholder="e.g. v5, or unknown" {...register("generatorVersion")} aria-invalid={!!errors.generatorVersion} />
        {errors.generatorVersion && <p className="text-xs text-destructive-text">{errors.generatorVersion.message}</p>}
      </div>

      <div className="space-y-1.5">
        <Label htmlFor="prov-plan">Plan</Label>
        <p id="prov-plan-hint" className="text-xs text-muted-foreground">
          The plan you had when you made it, for example Free or Pro. "unknown" is fine.
        </p>
        <Input
          id="prov-plan"
          aria-describedby="prov-plan-hint"
          {...register("generatorPlan")}
          aria-invalid={!!errors.generatorPlan}
        />
        {errors.generatorPlan && <p className="text-xs text-destructive-text">{errors.generatorPlan.message}</p>}
      </div>

      <div className="space-y-1.5">
        <Label htmlFor="prov-channel">Where you downloaded it</Label>
        <select id="prov-channel" className={SELECT_CLASS} {...register("downloadChannel")} aria-invalid={!!errors.downloadChannel}>
          <option value="">Choose…</option>
          {CHANNEL_ORDER.map((c) => (
            <option key={c} value={c}>{CHANNEL_LABELS[c]}</option>
          ))}
        </select>
        {errors.downloadChannel && <p className="text-xs text-destructive-text">{errors.downloadChannel.message}</p>}
      </div>

      <fieldset className="space-y-3 rounded-md border p-3" aria-describedby={errors.partsGroup ? "prov-parts-error" : undefined}>
        <legend className="px-1 text-sm font-medium">How each part was made</legend>
        {errors.partsGroup && (
          <p id="prov-parts-error" className="text-xs text-destructive-text">{errors.partsGroup.message}</p>
        )}
        {PART_ORDER.map((part) => {
          const partErrors = errors.parts?.[part];
          const origin = origins[part];
          return (
            <div key={part} className="space-y-1.5">
              <Label htmlFor={partFieldId(part)}>{PART_LABELS[part]}</Label>
              <select
                id={partFieldId(part)}
                className={SELECT_CLASS}
                {...register(`parts.${part}.origin`)}
                aria-invalid={!!partErrors?.origin}
              >
                <option value="">Choose…</option>
                {ORIGIN_ORDER.map((o) => (
                  <option key={o} value={o}>{ORIGIN_LABELS[o]}</option>
                ))}
              </select>
              {partErrors?.origin && <p className="text-xs text-destructive-text">{partErrors.origin.message}</p>}
              {origin !== "" && isAiOrigin(origin) && (
                <div className="space-y-1.5 pl-3">
                  <Label htmlFor={toolFieldId(part)} className="text-xs font-normal">Different tool for this part (optional)</Label>
                  <Input id={toolFieldId(part)} {...register(`parts.${part}.toolName`)} aria-invalid={!!partErrors?.toolName} />
                  {partErrors?.toolName && <p className="text-xs text-destructive-text">{partErrors.toolName.message}</p>}
                </div>
              )}
            </div>
          );
        })}
        <LinesPreview origins={origins} seed={trackId} />
        <LiveLabel origins={origins} />
      </fieldset>

      <div className="space-y-1.5">
        <Label htmlFor="prov-disclosure">Anything else to disclose (optional)</Label>
        <Textarea id="prov-disclosure" rows={3} {...register("disclosureText")} aria-invalid={!!errors.disclosureText} />
        {errors.disclosureText && <p className="text-xs text-destructive-text">{errors.disclosureText.message}</p>}
      </div>

      <div className="space-y-2 rounded-md border p-3">
        {wording.isPlaceholder && (
          <p className="text-xs font-semibold text-warning-text">Placeholder wording: Legal has not written the final text yet.</p>
        )}
        <label htmlFor="prov-attest" className="flex min-h-11 items-start gap-2 text-sm">
          <input id="prov-attest" type="checkbox" className="mt-1 h-4 w-4" {...register("attested")} aria-invalid={!!errors.attested} />
          <span>{wording.text}</span>
        </label>
        {errors.attested && <p className="text-xs text-destructive-text">{errors.attested.message}</p>}
      </div>
      </fieldset>

      {error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(error, "Your AI provenance could not be saved. Please try again.")}</p>}

      {!locked && (
        <Button type="submit" className="min-h-11" disabled={isLoading} {...suspendedButtonProps(suspended)}>
          {isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
          Save provenance
        </Button>
      )}
      <LiveAnnouncement message={announcement} />
    </form>
  );
}
