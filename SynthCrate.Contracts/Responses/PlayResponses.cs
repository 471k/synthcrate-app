namespace SynthCrate.Contracts.Responses;

/// <summary>A signed play token (risk-areas P4.1). Send it back to complete the play before it expires.</summary>
public record StartPlayResponse(string PlayToken, DateTime ExpiresAt);

/// <summary>
/// A creator's view of one track's plays (risk-areas P4.7): totals and excluded plays in coarse categories only, so
/// the exact fraud thresholds are not revealed.
/// </summary>
public record TrackStatsResponse(
    Guid TrackId,
    int QualifiedPlays,
    int ChartEligiblePlays,
    int FilteredAsAutomated,
    int Duplicates,
    int OwnPlays,
    int BelowThreshold,
    int NotCountedTowardCharts,
    int WhileNotVisible,
    DateOnly? FirstDay,
    DateOnly? LastDay);

/// <summary>Admin: excluded plays per exact reason code, for answering disputes (risk-areas P4.7).</summary>
public record TrackPlayExclusionsResponse(Guid TrackId, int QualifiedPlays, int ChartEligiblePlays, List<PlayExclusionCountResponse> Exclusions);

public record PlayExclusionCountResponse(string Reason, int Count);

/// <summary>
/// A track row (charts, discover, genre, creator and home pages). <c>CoverUrl</c> is its release's cover (D18 CV6).
/// D24 (DP3): <c>DurationMs</c> is the track's length (null until known), <c>PublishedAt</c> its publish date,
/// <c>GenreName</c> and <c>GenreSlug</c> its own genre (null without one), and <c>VocalsMode</c> the declared vocals
/// (Instrumental, SyntheticVocals, HumanVocals or MixedVocals; null without provenance). D37 (AI2):
/// <c>AiClassification</c> is the AS1 label, FullyAi or AiAssisted (null without provenance). D58 (PD132):
/// <c>PartOrigins</c> is five characters in <c>PART_ORDER</c> (composition, lyrics, vocals, instrumentation,
/// post-production): A = AI, S = AI-assisted, H = person, N = none; null when the track has no provenance.
/// D60 (PD149): <c>HasPreview</c> is true when the track has a rendered preview clip, so the row shows its play control
/// without asking for a link first; the link itself comes from <c>GET /api/v1/tracks/{slug}/preview</c>.
/// </summary>
public record ChartTrackResponse(
    Guid Id, string Title, string Slug, string CreatorName, string? CreatorSlug, string? GeneratorName, string? CoverUrl = null,
    int? DurationMs = null, DateTime? PublishedAt = null, string? GenreName = null, string? GenreSlug = null, string? VocalsMode = null,
    string? AiClassification = null, string? PartOrigins = null, bool HasPreview = false);

public record ChartEntryResponse(int Rank, int? PreviousRank, ChartTrackResponse Track);

/// <summary>
/// One page of a current chart (risk-areas P4.6). <c>NextCursor</c> is the rank to pass as <c>after</c> for the next
/// page, null at the end. Entries are filtered through the visibility rule on read.
/// </summary>
public record ChartResponse(
    string ChartType,
    string? GenreSlug,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    int? Version,
    DateTime? ComputedAt,
    List<ChartEntryResponse> Entries,
    int? NextCursor);

/// <summary>Admin: a staff pick.</summary>
public record StaffPickResponse(Guid Id, int SortOrder, DateTime AddedAt, ChartTrackResponse Track, bool IsPubliclyVisible);
