// Mirrors SynthCrate.Contracts (CreatorCatalogRequests/Responses, ProvenanceRequests/Responses). Enum values
// travel as their names.

export type TrackStatus = "Uploaded" | "Processing" | "Processed" | "Published" | "Failed" | "Hidden" | "TakenDown";
export type ReleaseStatus = "Draft" | "Published" | "Hidden" | "TakenDown";
export type VocalsMode = "Instrumental" | "SyntheticVocals" | "HumanVocals" | "MixedVocals";
export type HumanEditingFlag = "Edited" | "Arranged";

/** Provenance v2 (D31, PV1): the five parts a creator declares, and how each was made. */
export type ProvenancePart = "Composition" | "Lyrics" | "Vocals" | "Instrumentation" | "PostProduction";
export type PartOrigin = "AiGenerated" | "AiAssisted" | "Human" | "NotApplicable";
/** Where the creator downloaded the track (AS3; recorded, not enforced). */
export type DownloadChannel = "GeneratorWebsite" | "GeneratorApp" | "GeneratorApi" | "ThirdPartyTool" | "Other";
/** The AS1 label (PV4). */
export type AiClassification = "FullyAi" | "AiAssisted";

export interface ProvenancePartDeclaration {
  part: ProvenancePart;
  origin: PartOrigin;
  /** A tool other than the main generator, for AI origins only. */
  toolName: string | null;
}

export interface CreatorRelease {
  id: string;
  title: string;
  slug: string;
  status: ReleaseStatus;
  publishedAt: string | null;
  createdAt: string;
  updatedAt: string;
  /** Why the owner can't delete it right now (D19 DL2); null or absent when they can. */
  deleteBlockedReason?: string | null;
  /** The release cover's public URL (D18); null when there is none. */
  coverUrl: string | null;
}

export interface CreatorTrack {
  id: string;
  releaseId: string;
  title: string;
  slug: string;
  status: TrackStatus;
  /** The track's genre: a family from the managed list (D50). Required to publish. */
  genreId: string | null;
  /** One of that family's sub-genres, or none (D50). */
  subGenreId?: string | null;
  publishedAt: string | null;
  createdAt: string;
  updatedAt: string;
  originalBytes?: number | null;
  originalContentType?: string | null;
  failureReason?: string | null;
  inspectionPending?: boolean;
  publishBlockedReason?: string | null;
  /** Why the owner can't delete it right now (D19 DL2); set on the single-track read. */
  deleteBlockedReason?: string | null;
  /** PD75: the track or its release is taken down, so the owner can't change it (read-only views). */
  lockedByModeration?: boolean;
  /** D60 (PD149): the track has a preview clip the owner can audition. */
  hasPreview?: boolean;
}

export interface StartOriginalUploadResponse {
  uploadUrl: string;
  signedContentType: string;
  expiresAt: string;
  maxBytes: number;
  acceptedFormats: string[];
}

export interface CreatorQuotaItem {
  key: "uploads_per_day" | "tracks_total" | "storage_bytes_total" | "pending_uploads";
  label: string;
  used: number;
  limit: number;
  overridden: boolean;
}

export interface CreatorQuota {
  tier: "New" | "Standard" | "Trusted";
  items: CreatorQuotaItem[];
  uploadsPerDayResetsAt: string | null;
  /** The largest file accepted, on the creator's own read; checked before an upload starts. */
  maxFileBytes?: number | null;
}

/** One deleted track or release within the restore window (D19 P3, admin). */
export interface DeletedCatalogItem {
  id: string;
  type: "Track" | "Release";
  title: string;
  creatorName: string;
  deletedAt: string;
  daysLeft: number;
  storagePurged: boolean;
  trackCount: number;
}

export interface DeletedCatalogPage {
  items: DeletedCatalogItem[];
  totalCount: number;
  page: number;
  pageSize: number;
  restoreDays: number;
}

/** A presigned PUT for one release cover (D18): send the file there, then complete with `uploadId`. */
export interface StartReleaseCoverUploadResponse {
  uploadUrl: string;
  uploadId: string;
  contentType: string;
  expiresAt: string;
  maxBytes: number;
}

export interface CreatorReleaseWithTracks {
  release: CreatorRelease;
  tracks: CreatorTrack[];
}

export interface CreatorReleasePage {
  items: CreatorReleaseWithTracks[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AiGenerator {
  id: string;
  name: string;
  slug: string;
  isOther: boolean;
}

export interface AdminAiGenerator extends AiGenerator {
  isActive: boolean;
  sortOrder: number;
}

export interface AttestationWording {
  version: number;
  text: string;
  isPlaceholder: boolean;
  effectiveFrom: string;
}

export interface TrackProvenance {
  generatorId: string;
  generatorName: string;
  generatorVersion: string;
  otherGeneratorName: string | null;
  vocalsMode: VocalsMode;
  humanEditing: HumanEditingFlag[];
  disclosureText: string | null;
  attestationVersion: number;
  attestedAt: string | null;
  isComplete: boolean;
  /** The five parts, in order (D31). `vocalsMode` and `humanEditing` are derived from them. */
  parts: ProvenancePartDeclaration[];
  classification: AiClassification | null;
  /** AS3; null on rows declared before D31. Never public. */
  generatorPlan: string | null;
  downloadChannel: DownloadChannel | null;
}

export interface CreatorTrackProvenance {
  trackId: string;
  provenance: TrackProvenance | null;
  currentAttestation: AttestationWording;
  attestationIsCurrent: boolean;
}

export interface SaveTrackProvenanceRequest {
  generatorId: string;
  generatorVersion: string;
  otherGeneratorName: string | null;
  /** Exactly the five parts, each once (D31, PV7). */
  parts: ProvenancePartDeclaration[];
  generatorPlan: string;
  downloadChannel: DownloadChannel;
  disclosureText: string | null;
  attestationVersion: number;
  attested: boolean;
}

export interface PublicProvenance {
  generatorName: string;
  generatorVersion: string;
  vocalsMode: VocalsMode;
  humanEditing: HumanEditingFlag[];
  disclosureText: string | null;
  summary: string;
  parts: ProvenancePartDeclaration[];
  classification: AiClassification | null;
}

/**
 * AI detection (P3.1): the public state of a track's latest completed scan. Numbers only when "Scored". "UnderReview"
 * and "Reviewed" (PD67) reach listeners only: the detector said human-made and the team is reviewing it, or reviewed it.
 * Listeners never get the verdict "Human-made"; the creator's own view still can.
 */
export type AiDetectionState = "Scored" | "Inconclusive" | "NotScanned" | "Hidden" | "UnderReview" | "Reviewed";
export type AiDetectionVerdict = "Human-made" | "Fully AI-generated" | "AI-generated, processed";

export interface PublicAiDetection {
  state: AiDetectionState;
  aiInvolvementPercent: number | null;
  verdict: AiDetectionVerdict | null;
  likelyGenerator: string | null;
  vocalsAiPercent: number | null;
  instrumentalAiPercent: number | null;
  partialAnalysis: boolean;
  analyzedSeconds: number | null;
  scannedAt: string | null;
  detectorVersion: string | null;
}

export type AiScanStatus = "Pending" | "Running" | "Completed" | "Failed" | "Skipped";

/** AI detection (P3.1): the creator's view of an owned track's detection. */
export interface CreatorAiDetection {
  public: PublicAiDetection;
  hiddenByAdmin: boolean;
  latestStatus: AiScanStatus | null;
  latestFailureCode: string | null;
  probabilityAi: number | null;
  confidence: number | null;
  declaredGenerator: string | null;
  declaredVocals: VocalsMode | null;
  reviewRequestOpen: boolean;
  hasCompletedScan: boolean;
  nextRescanDue: string | null;
  /** PD70: the state listeners get on the track page (D39's PD67 rule), which can differ from `public` here. */
  listenerState: AiDetectionState;
}

/** AI detection (P3.1): one scan row on the admin page. */
export interface AdminAiScan {
  id: string;
  trackId: string;
  trackTitle: string;
  trackSlug: string;
  creatorName: string;
  trigger: "Upload" | "Rescan" | "AdminRequest" | "CreatorReviewRequest";
  status: AiScanStatus;
  priority: number;
  attempts: number;
  requestedAt: string;
  startedAt: string | null;
  completedAt: string | null;
  nextAttemptAt: string | null;
  vendor: string;
  vendorModelVersion: string | null;
  audioSource: string | null;
  durationSeconds: number | null;
  analyzedDurationSeconds: number | null;
  probabilityAi: number | null;
  confidence: number | null;
  prediction: "HumanMade" | "PureAi" | "ProcessedAi" | null;
  mostLikelyGenerator: string | null;
  vocalsAiProbability: number | null;
  instrumentalAiProbability: number | null;
  windowCount: number | null;
  aiWindowCount: number | null;
  aiInvolvementPercent: number | null;
  meanWindowAiScore: number | null;
  chunkThresholdUsed: number | null;
  failureCode: string | null;
  scoreHidden: boolean;
  scoreHiddenReason: string | null;
}

export interface AdminAiScanPage {
  items: AdminAiScan[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AdminAiScanDetail {
  scan: AdminAiScan;
  vendorResponseJson: string | null;
}

export interface AiDetectionStatus {
  enabled: boolean;
  configured: boolean;
  vendorTermsReviewed: boolean;
  vendor: string;
  usedToday: number;
  limitPerDay: number;
  usedThisMonth: number;
  limitPerMonth: number;
  vendorRemainingDaily: number | null;
  vendorRemainingMonthly: number | null;
  pausedUntil: string | null;
  pending: number;
  failedLast7Days: number;
  tracksInScope: number;
  rescanIntervalDays: number;
  backlogFitsInterval: boolean;
  fullRescanDays: number | null;
}

export interface PublicTrack {
  id: string;
  title: string;
  slug: string;
  creatorName: string;
  creatorSlug: string | null;
  releaseTitle: string;
  releaseSlug: string;
  genreName: string | null;
  /** The track's sub-genre, when it has one (D50): the page shows "House › Deep House". */
  subGenreName?: string | null;
  durationMs: number | null;
  publishedAt: string | null;
  provenance: PublicProvenance | null;
  aiDetection: PublicAiDetection;
  /** Its release's cover (D18); null when the release has none. */
  coverUrl: string | null;
  /** D60 (PD149): the track has a preview clip, so the page shows a play button. */
  hasPreview?: boolean;
}

export const VOCALS_LABELS: Record<VocalsMode, string> = {
  Instrumental: "Instrumental (no vocals)",
  SyntheticVocals: "AI-generated vocals",
  HumanVocals: "Human vocals",
  MixedVocals: "A mix of human and AI vocals",
};

export const STATUS_LABELS: Record<TrackStatus | ReleaseStatus, string> = {
  Uploaded: "Waiting for audio",
  Processing: "Processing",
  Processed: "Ready to publish",
  Published: "Published",
  Failed: "Failed",
  Hidden: "Hidden",
  TakenDown: "Taken down",
  Draft: "Draft",
};

/** A public release page (risk-areas P6): the release and its publicly visible tracks. */
export interface PublicRelease {
  id: string;
  title: string;
  slug: string;
  creatorName: string;
  creatorSlug: string | null;
  publishedAt: string | null;
  /** `aiClassification` (PD100, D49): the AS1 label, as on a catalog row; null without provenance. */
  tracks: {
    id: string; title: string; slug: string; durationMs: number | null; generatorName: string | null;
    aiClassification: AiClassification | null;
    /** D58 (PD132): the row's five part origins, as on a catalog row. */
    partOrigins?: string | null;
    /** D60 (PD149): as on a catalog row. */
    hasPreview?: boolean;
  }[];
  /** The release cover (D18); null when there is none. */
  coverUrl: string | null;
}

/** A track row on the catalog front page (UX2): the same shape as a chart entry's track. */
export interface PublicCatalogTrack {
  id: string;
  title: string;
  slug: string;
  creatorName: string;
  creatorSlug: string | null;
  generatorName: string | null;
  /** The track's release cover (D18); null when it has none. */
  coverUrl: string | null;
  /** D24 DP3: length (null until known), publish date, the track's own genre and its declared vocals. */
  durationMs: number | null;
  publishedAt: string | null;
  genreName: string | null;
  genreSlug: string | null;
  vocalsMode: VocalsMode | null;
  /** D37 (AI2): the AS1 label, "FullyAi" or "AiAssisted"; null without provenance. */
  aiClassification?: AiClassification | null;
  /**
   * D58 (PD132): the five part origins in `PART_ORDER`, one letter each: A = AI, S = AI-assisted, H = person, N = none;
   * null without provenance. Read it with `parsePartOrigins`; anything that isn't five of those letters draws no lines.
   */
  partOrigins?: string | null;
  /** D60 (PD149): the track has a preview clip, so its row shows a play control. */
  hasPreview?: boolean;
}

/** `GET /api/v1/creators/{slug}`: the public music creator page (UX3). */
export interface PublicCreator {
  id: string;
  name: string;
  slug: string;
  bio: string | null;
  profileImageUrl: string | null;
  /** A wide 4:1 banner (D16); null when the creator hasn't set one. */
  headerImageUrl: string | null;
  socialLinks: { platform: string; handle: string; isVerified: boolean; profileUrl: string }[];
  tracks: PublicCatalogTrack[];
  releases: { id: string; title: string; slug: string; publishedAt: string | null; trackCount: number; coverUrl: string | null }[];
}

/** `GET /api/v1/tracks`: a page of publicly visible tracks, newest first (UX2 home page; UX4 `/discover`). */
export interface PublicTrackList {
  tracks: PublicCatalogTrack[];
  page: number;
  pageSize: number;
  totalCount: number;
}

/** `/discover`'s non-default orders (D24 DP4); no value means newest first. */
export type PublicTrackSort = "oldest" | "title";

/** D53 (L5): `/discover`'s release-date filter, the past week, month or year; no value means any time. */
export type ReleasedWindow = "7d" | "30d" | "365d";

/**
 * The `/discover` filters (UX4): slugs for genre and generator, a `VocalsMode` name for vocals, an `AiClassification`
 * name for the AI use filter (D37; "AI use" since PD91, D48); and the sort (D24).
 */
export interface PublicTrackListArgs {
  page?: number;
  pageSize?: number;
  genre?: string;
  generator?: string;
  vocals?: VocalsMode;
  classification?: AiClassification;
  sort?: PublicTrackSort;
  released?: ReleasedWindow;
}

/** A sub-genre in the managed genre list (D50). */
export interface SubGenreOption {
  id: string;
  name: string;
  slug: string;
  isActive: boolean;
}

/** A genre (a family) in the managed list, with its sub-genres, both alphabetical (D50). */
export interface GenreOption {
  id: string;
  name: string;
  slug: string;
  /** False once an admin switched it off: not offered for new choices, kept by the tracks that have it. */
  isActive: boolean;
  /** How many publicly visible tracks have it. Discover lists the genres with at least one (GS5). */
  visibleTrackCount: number;
  subGenres: SubGenreOption[];
}

/** `GET /api/v1/catalog/genres` (D50): every genre with its sub-genres, active and inactive; each picker filters. */
export interface GenreOptions {
  items: GenreOption[];
}

/**
 * A genre as the admin page lists it (D50): a genre (`parentGenreId` null) or a sub-genre. `trackCount` is every track
 * that has it, deleted ones left out; `visibleTrackCount` the publicly visible ones.
 */
export interface AdminGenre {
  id: string;
  name: string;
  slug: string;
  parentGenreId: string | null;
  isActive: boolean;
  trackCount: number;
  visibleTrackCount: number;
}

/** What a track edit sends (D50 GS7): the title with the genre and the sub-genre, always, so neither is cleared by accident. */
export interface UpdateTrackArgs {
  id: string;
  title: string;
  genreId: string | null;
  subGenreId: string | null;
}

/** `GET /api/v1/genres`: the genres with enough visible tracks to be indexed (UX2). */
export interface PublicGenreList {
  genres: { id: string; name: string; slug: string }[];
}

/** A sub-genre on its genre's public page, for the page's filter (D50 GS5). */
export interface PublicSubGenre {
  name: string;
  slug: string;
  /** Publicly visible tracks that have it, whatever the page's filter. */
  visibleTrackCount: number;
}

/**
 * A public genre page (risk-areas P6): the genre's most recent publicly visible tracks, or with `?sub=` those of one
 * of its sub-genres (D50). `subGenres` lists every sub-genre of the genre, alphabetical.
 */
export interface PublicGenre {
  id: string;
  name: string;
  slug: string;
  tracks: PublicCatalogTrack[];
  subGenres?: PublicSubGenre[] | null;
}

/** D53 (DS1): the search types, the text's length and the last page (the API's validator says the same). */
export const SEARCH_TYPES = ["all", "tracks", "releases", "creators"] as const;
export type CatalogSearchType = (typeof SEARCH_TYPES)[number];
export const SEARCH_MIN_LENGTH = 2;
export const SEARCH_MAX_LENGTH = 100;
export const SEARCH_MAX_PAGE = 10;

/** One group of results (DS4): `count` is capped at 50, `countCapped` means "50+"; `hasMore`: another page exists. */
export interface CatalogSearchGroup<T> {
  items: T[];
  count: number;
  countCapped: boolean;
  hasMore: boolean;
}

export interface CatalogSearchReleaseItem {
  id: string;
  title: string;
  slug: string;
  creatorName: string;
  creatorSlug: string | null;
  coverUrl: string | null;
  publishedAt: string | null;
}

export interface CatalogSearchCreatorItem {
  id: string;
  name: string;
  slug: string;
  imageUrl: string | null;
}

/** `GET /api/v1/search` (D53, PD85): a group is null when the type leaves it out. */
export interface CatalogSearchResponse {
  type: CatalogSearchType;
  page: number;
  tracks: CatalogSearchGroup<PublicCatalogTrack> | null;
  releases: CatalogSearchGroup<CatalogSearchReleaseItem> | null;
  creators: CatalogSearchGroup<CatalogSearchCreatorItem> | null;
}

export interface CatalogSearchArgs {
  q: string;
  type: CatalogSearchType;
  page: number;
}
