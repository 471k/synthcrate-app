import type { HumanEditingFlag, PartOrigin, ProvenancePartDeclaration, VocalsMode } from "../tracks.types";

/**
 * Test fixtures for provenance v2 (D31): the parts a v1 declaration maps to, the same mapping the API's migration and
 * `ProvenanceParts.FromV1` use (PV6), so a fixture's derived `vocalsMode` / `humanEditing` stay consistent.
 */
export function v1Parts(vocals: VocalsMode, editing: HumanEditingFlag[] = []): ProvenancePartDeclaration[] {
  const vocalsOrigin: Record<VocalsMode, PartOrigin> = {
    Instrumental: "NotApplicable",
    SyntheticVocals: "AiGenerated",
    HumanVocals: "Human",
    MixedVocals: "AiAssisted",
  };
  return [
    { part: "Composition", origin: editing.includes("Arranged") ? "AiAssisted" : "AiGenerated", toolName: null },
    { part: "Lyrics", origin: vocals === "Instrumental" ? "NotApplicable" : "AiGenerated", toolName: null },
    { part: "Vocals", origin: vocalsOrigin[vocals], toolName: null },
    { part: "Instrumentation", origin: "AiGenerated", toolName: null },
    { part: "PostProduction", origin: editing.includes("Edited") ? "Human" : "AiGenerated", toolName: null },
  ];
}
