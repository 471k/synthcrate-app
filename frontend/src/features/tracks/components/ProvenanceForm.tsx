import { useState } from "react";
import { zodResolver } from "@hookform/resolvers/zod";
import { Loader2 } from "lucide-react";
import { useForm, useWatch } from "react-hook-form";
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
import { VOCALS_LABELS, type CreatorTrackProvenance, type HumanEditingFlag, type VocalsMode } from "../tracks.types";

const VOCALS: VocalsMode[] = ["Instrumental", "SyntheticVocals", "HumanVocals", "MixedVocals"];
const SELECT_CLASS =
  "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2";

// Mirrors SaveTrackProvenanceValidator (and the entity's "Other needs a name" rule).
function buildSchema(otherIds: Set<string>) {
  return z
    .object({
      generatorId: z.string().min(1, "Choose the AI generator you used."),
      generatorVersion: z.string().trim().min(1, "Enter the generator's version, or \"unknown\".").max(64, "At most 64 characters."),
      otherGeneratorName: z.string().max(100, "At most 100 characters."),
      vocalsMode: z.enum(["Instrumental", "SyntheticVocals", "HumanVocals", "MixedVocals"]),
      edited: z.boolean(),
      arranged: z.boolean(),
      disclosureText: z.string().max(1000, "At most 1000 characters."),
      attested: z.boolean().refine((v) => v, "Accept the attestation to save."),
    })
    .refine((v) => !otherIds.has(v.generatorId) || v.otherGeneratorName.trim().length > 0, {
      path: ["otherGeneratorName"],
      message: "You chose \"Other\", so enter the name of the tool you used.",
    });
}

type FormValues = z.infer<ReturnType<typeof buildSchema>>;

const FIELD_LABELS: Record<string, { id: string; label: string }> = {
  generatorId: { id: "prov-generator", label: "AI generator" },
  generatorVersion: { id: "prov-version", label: "Version" },
  otherGeneratorName: { id: "prov-other", label: "Tool name" },
  vocalsMode: { id: "prov-vocals", label: "Vocals" },
  disclosureText: { id: "prov-disclosure", label: "Anything else to disclose" },
  attested: { id: "prov-attest", label: "Attestation" },
};

function defaultsFrom(data: CreatorTrackProvenance | undefined): Partial<FormValues> {
  const p = data?.provenance;
  return {
    generatorId: p?.generatorId ?? "",
    generatorVersion: p?.generatorVersion ?? "",
    otherGeneratorName: p?.otherGeneratorName ?? "",
    vocalsMode: p?.vocalsMode ?? "SyntheticVocals",
    edited: p?.humanEditing.includes("Edited") ?? false,
    arranged: p?.humanEditing.includes("Arranged") ?? false,
    disclosureText: p?.disclosureText ?? "",
    attested: false,
  };
}

/** Loads what the form needs, then renders it once (so the defaults are the saved values). */
/** `suspended` (SF4, D29): every field and the save button are disabled and described by the suspended notice. */
export function ProvenanceForm({ trackId, suspended = false }: { trackId: string; suspended?: boolean }) {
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
  return <ProvenanceFormFields trackId={trackId} data={provenance.data} generators={generators.data} suspended={suspended} />;
}

function ProvenanceFormFields({
  trackId,
  data,
  generators,
  suspended,
}: {
  trackId: string;
  data: CreatorTrackProvenance;
  generators: { id: string; name: string; isOther: boolean }[];
  suspended: boolean;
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
  const wording = data.currentAttestation;
  const errorItems: FormErrorItem[] = Object.entries(errors).flatMap(([key, value]) => {
    const meta = FIELD_LABELS[key];
    return meta && value?.message ? [{ fieldId: meta.id, label: meta.label, message: String(value.message) }] : [];
  });

  async function onValid(values: FormValues) {
    setAnnouncement("");
    const humanEditing: HumanEditingFlag[] = [
      ...(values.edited ? (["Edited"] as const) : []),
      ...(values.arranged ? (["Arranged"] as const) : []),
    ];
    const result = await save({
      id: trackId,
      body: {
        generatorId: values.generatorId,
        generatorVersion: values.generatorVersion.trim(),
        otherGeneratorName: isOther ? values.otherGeneratorName.trim() : null,
        vocalsMode: values.vocalsMode,
        humanEditing,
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
      <FormErrorSummary items={errorItems} attempt={attempt} />

      {/* SF4: a disabled fieldset disables every field inside it at once; it is described by the suspended notice. */}
      <fieldset className="m-0 min-w-0 space-y-4 border-0 p-0" {...suspendedFieldProps(suspended)}>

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
        <Label htmlFor="prov-vocals">Vocals</Label>
        <select id="prov-vocals" className={SELECT_CLASS} {...register("vocalsMode")}>
          {VOCALS.map((v) => (
            <option key={v} value={v}>{VOCALS_LABELS[v]}</option>
          ))}
        </select>
      </div>

      <fieldset className="space-y-2">
        <legend className="text-sm font-medium">What a person did to the audio</legend>
        <label className="flex min-h-11 items-center gap-2 text-sm">
          <input type="checkbox" className="h-4 w-4" {...register("edited")} /> Edited (cut, mixed or mastered)
        </label>
        <label className="flex min-h-11 items-center gap-2 text-sm">
          <input type="checkbox" className="h-4 w-4" {...register("arranged")} /> Arranged (structured the parts)
        </label>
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

      <Button type="submit" className="min-h-11" disabled={isLoading} {...suspendedButtonProps(suspended)}>
        {isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
        Save provenance
      </Button>
      <LiveAnnouncement message={announcement} />
    </form>
  );
}
