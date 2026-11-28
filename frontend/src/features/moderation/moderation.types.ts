/** Reports, decisions, appeals, flags and protected names (risk-areas P5). Mirrors SynthCrate.Contracts. */

export type TargetType = "Track" | "Release" | "CreatorProfile";
export type ReportReason = "Impersonation" | "RightsClaim" | "HatefulContent" | "Spam" | "Other";
export type ReportStatus = "Open" | "Triaged" | "Actioned" | "Dismissed";
export type ModerationAction = "Dismiss" | "Hide" | "TakeDown" | "Warn" | "Suspend";
export type GroundCode = "Impersonation" | "RightsInfringement" | "HatefulContent" | "Spam" | "MissingOrFalseAiDisclosure" | "Other";
export type AppealStatus = "Pending" | "Upheld" | "Rejected";

export const REPORT_REASONS: ReportReason[] = ["RightsClaim", "Impersonation", "HatefulContent", "Spam", "Other"];
export const REASON_LABELS: Record<ReportReason, string> = {
  RightsClaim: "It uses my work without permission (rights claim)",
  Impersonation: "It impersonates me or another artist",
  HatefulContent: "Hateful or abusive content",
  Spam: "Spam or misleading",
  Other: "Something else",
};
export const SHORT_REASON_LABELS: Record<ReportReason, string> = {
  RightsClaim: "Rights claim",
  Impersonation: "Impersonation",
  HatefulContent: "Hateful content",
  Spam: "Spam",
  Other: "Other",
};
export const NEEDS_CONTACT: ReportReason[] = ["RightsClaim", "Impersonation"];

export const TARGET_LABELS: Record<TargetType, string> = { Track: "Track", Release: "Release", CreatorProfile: "Creator" };
export const STATUSES: ReportStatus[] = ["Open", "Triaged", "Actioned", "Dismissed"];

export const ACTION_LABELS: Record<ModerationAction, string> = {
  Dismiss: "Dismiss (no action)",
  Warn: "Warn the creator",
  Hide: "Hide",
  TakeDown: "Take down",
  Suspend: "Suspend the creator",
};
/** Which actions fit which target (mirrors ModerationTargets.Fits on the server). */
export const ACTIONS_FOR: Record<TargetType, ModerationAction[]> = {
  Track: ["Dismiss", "Warn", "Hide", "TakeDown"],
  Release: ["Dismiss", "Warn", "Hide", "TakeDown"],
  CreatorProfile: ["Dismiss", "Warn", "Suspend"],
};
/** Actions that ask for confirmation before they are sent (risk-areas P8: dismissing closes the report for good). */
export const CONFIRM_ACTIONS: ModerationAction[] = ["TakeDown", "Suspend", "Dismiss"];

export const GROUNDS: GroundCode[] = ["RightsInfringement", "Impersonation", "HatefulContent", "Spam", "MissingOrFalseAiDisclosure", "Other"];
export const GROUND_LABELS: Record<GroundCode, string> = {
  RightsInfringement: "Rights infringement",
  Impersonation: "Impersonation",
  HatefulContent: "Hateful content",
  Spam: "Spam",
  MissingOrFalseAiDisclosure: "Missing or false AI disclosure",
  Other: "Other",
};

export interface FileReportRequest {
  targetType: TargetType;
  targetId: string;
  reason: ReportReason;
  explanationText: string;
  reporterName?: string;
  reporterEmail?: string;
  goodFaithConfirmed?: boolean;
  claimedWorkUrl?: string;
  impersonatedPartyName?: string;
  website?: string;
}

export interface StatementOfReasons {
  decisionId: string;
  decidedAt: string;
  targetType: string;
  targetId: string;
  targetTitle: string;
  action: ModerationAction;
  groundCode: GroundCode;
  groundText: string;
  factsAndCircumstances: string;
  basedOnNotice: boolean;
  automatedMeans: boolean;
  territorialScope: string;
  redressInfo: string;
  appealWindowDays: number;
}

export interface ModerationTarget {
  type: TargetType;
  id: string;
  title: string;
  status: string;
  creatorArtistId: string | null;
  creatorName: string | null;
  publicPath: string | null;
}

export interface ReportSummary {
  id: string;
  targetType: TargetType;
  targetId: string;
  targetTitle: string | null;
  reason: ReportReason;
  status: ReportStatus;
  priority: "Normal" | "High";
  assignedAdminId: string | null;
  isAnonymous: boolean;
  createdAt: string;
}

export interface ReportPage {
  items: ReportSummary[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface ModerationNote {
  id: string;
  adminId: string;
  text: string;
  createdAt: string;
}

export interface ModerationDecision {
  id: string;
  reportId: string | null;
  targetType: TargetType;
  targetId: string;
  action: ModerationAction;
  groundCode: GroundCode;
  countsAsStrike: boolean;
  previousStatus: string | null;
  decidedByAdminId: string;
  decidedAt: string;
  creatorNotifiedAt: string | null;
  statement: StatementOfReasons;
}

export interface ReportDetail {
  id: string;
  reason: ReportReason;
  status: ReportStatus;
  priority: "Normal" | "High";
  assignedAdminId: string | null;
  reporterUserId: string | null;
  reporterName: string | null;
  reporterEmail: string | null;
  goodFaithConfirmed: boolean;
  explanationText: string;
  claimedWorkUrl: string | null;
  impersonatedPartyName: string | null;
  createdAt: string;
  reporterNotifiedAt: string | null;
  target: ModerationTarget | null;
  otherOpenReportsOnTarget: number;
  notes: ModerationNote[];
  decisions: ModerationDecision[];
}

export interface DecisionRequest {
  action: ModerationAction;
  groundCode: GroundCode;
  factsAndCircumstances: string;
  countsAsStrike: boolean;
}

/** The system signals the queue shows (risk-areas P1.5 and P5; the three AI ones from AI detection P1.3). */
export type ModerationFlagType =
  | "DuplicateAudio"
  | "ProtectedNameMatch"
  | "RepeatOffenderThreshold"
  | "ReporterAbuse"
  | "AiScanScoresHuman"
  | "AiVocalsDeclarationMismatch"
  | "AiScanReviewRequested";

export const FLAG_TYPE_LABELS: Record<ModerationFlagType, string> = {
  DuplicateAudio: "Duplicate audio",
  ProtectedNameMatch: "Protected name match",
  RepeatOffenderThreshold: "Repeat strikes",
  ReporterAbuse: "Reporter whose reports keep being dismissed",
  AiScanScoresHuman: "Scores as human-made",
  AiVocalsDeclarationMismatch: "Vocals don't match the declaration",
  AiScanReviewRequested: "Creator asked for an AI review",
};

/** A flag type's label; an unknown type (a newer server) shows as sent rather than blank. */
export function flagTypeLabel(type: string): string {
  return (FLAG_TYPE_LABELS as Record<string, string>)[type] ?? type;
}

export interface ModerationFlag {
  id: string;
  type: string;
  targetType: string;
  targetId: string;
  detail: string;
  status: "Open" | "Resolved";
  createdAt: string;
}

export interface ModerationAppeal {
  id: string;
  decisionId: string;
  appealText: string;
  appealedByUserId: string;
  appealedAt: string;
  status: AppealStatus;
  decidedAt: string | null;
  outcomeNote: string | null;
  decision: ModerationDecision;
}

export interface ProtectedName {
  id: string;
  displayName: string;
  normalizedName: string;
  addedAt: string;
}

export interface ModerationNotice {
  decisionId: string;
  action: ModerationAction;
  decidedAt: string;
  statement: StatementOfReasons;
  canAppeal: boolean;
  appealDeadline: string | null;
  appealStatus: AppealStatus | null;
  appealOutcomeNote: string | null;
}
