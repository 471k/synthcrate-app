using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Application.Moderation;

/// <summary>Builds and reads the frozen statement of reasons (risk-areas P5.1; DSA Art. 17 shape, Legal decides applicability).</summary>
public static class StatementOfReasons
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static StatementOfReasonsResponse Build(ModerationDecision decision, LoadedTarget target, int appealWindowDays) =>
        new(decision.Id, decision.DecidedAt, target.Type.ToString(), target.Id, target.Title, decision.Action.ToString(),
            decision.GroundCode.ToString(), ModerationWording.GroundText(decision.GroundCode), decision.FactsAndCircumstances,
            decision.BasedOnNotice, decision.AutomatedMeans, decision.TerritorialScope, decision.RedressInfoText, appealWindowDays);

    public static string Serialize(StatementOfReasonsResponse statement) => JsonSerializer.Serialize(statement, Json);

    public static StatementOfReasonsResponse Read(ModerationDecision decision) =>
        JsonSerializer.Deserialize<StatementOfReasonsResponse>(decision.StatementOfReasonsSnapshot, Json)
        ?? throw new InvalidOperationException($"Decision {decision.Id} has no statement of reasons.");

    public static ModerationDecisionResponse ToResponse(ModerationDecision d) =>
        new(d.Id, d.ReportId, d.TargetType.ToString(), d.TargetId, d.Action.ToString(), d.GroundCode.ToString(), d.CountsAsStrike,
            d.PreviousStatus, d.DecidedByAdminId, d.DecidedAt, d.CreatorNotifiedAt, Read(d));
}

/// <summary>
/// Takedown propagation (risk-areas P5.4): after a decision or restore that changes what the public can see, remove
/// the cached catalog, SEO and embed payloads for every affected page and enqueue the chart rebuild for every
/// affected track. The read paths also apply the visibility rule, so nothing depends on these running first.
/// It also enqueues the sitemap shard regeneration for the affected types (P6.5).
/// </summary>
public class ModerationPropagation(IAppDbContext db, IJobScheduler jobs, ICatalogCache cache)
{
    public async Task PropagateAsync(ModerationTargetType type, Guid targetId, CancellationToken ct)
    {
        List<(Guid Id, string Slug)> tracks = await ModerationTargets.AffectedTracksAsync(db, type, targetId, ct);
        List<string> keys = tracks.SelectMany(t => CatalogCacheKeys.ForTrack(t.Slug)).ToList();
        List<Guid> trackIds = tracks.Select(t => t.Id).ToList();

        // The release and creator pages list their tracks (titles and links in the payload and its JSON-LD), so every
        // affected track's release and creator page goes too, whatever the target type.
        HashSet<Guid> releaseIds = (await db.Tracks.AsNoTracking().Where(t => trackIds.Contains(t.Id))
            .Select(t => t.ReleaseId).Distinct().ToListAsync(ct)).ToHashSet();
        HashSet<Guid> artistIds = (await db.Tracks.AsNoTracking().Where(t => trackIds.Contains(t.Id))
            .Select(t => t.ArtistId).Distinct().ToListAsync(ct)).ToHashSet();
        if (type == ModerationTargetType.Release)
        {
            releaseIds.Add(targetId);
            Guid? artistId = await db.Releases.AsNoTracking().Where(r => r.Id == targetId).Select(r => (Guid?)r.ArtistId).FirstOrDefaultAsync(ct);
            if (artistId is Guid releaseArtist) artistIds.Add(releaseArtist);
        }
        else if (type == ModerationTargetType.CreatorProfile)
        {
            artistIds.Add(targetId);
            List<Guid> creatorReleases = await db.Releases.AsNoTracking().Where(r => r.ArtistId == targetId).Select(r => r.Id).ToListAsync(ct);
            releaseIds.UnionWith(creatorReleases);
        }

        List<string> releaseSlugs = await db.Releases.AsNoTracking().Where(r => releaseIds.Contains(r.Id)).Select(r => r.Slug).ToListAsync(ct);
        keys.AddRange(releaseSlugs.SelectMany(CatalogCacheKeys.ForRelease));
        List<string?> creatorSlugs = await db.Artists.AsNoTracking().Where(a => artistIds.Contains(a.Id)).Select(a => a.Slug).ToListAsync(ct);
        keys.AddRange(creatorSlugs.OfType<string>().SelectMany(CatalogCacheKeys.ForCreator));

        List<string> genreSlugs = await db.Tracks.AsNoTracking().Where(t => trackIds.Contains(t.Id) && t.GenreId != null)
            .Join(db.Genres, t => t.GenreId, g => g.Id, (t, g) => g.Slug).Distinct().ToListAsync(ct);
        keys.AddRange(genreSlugs.Select(CatalogCacheKeys.SeoGenre));
        keys.AddRange(CatalogCacheKeys.ForCharts());

        await cache.RemoveAsync(keys, ct);
        foreach ((Guid id, _) in tracks) jobs.EnqueueChartRebuildForTrack(id);
        jobs.EnqueueSitemapRegeneration(type switch
        {
            ModerationTargetType.Track => [SitemapTypes.Tracks, SitemapTypes.Releases, SitemapTypes.Creators, SitemapTypes.Genres, SitemapTypes.Charts],
            ModerationTargetType.Release => [SitemapTypes.Tracks, SitemapTypes.Releases, SitemapTypes.Creators, SitemapTypes.Genres, SitemapTypes.Charts],
            _ => SitemapTypes.All,
        });
    }
}

/// <summary>
/// Tells the creator and the reporter (risk-areas P5.3). Email through <see cref="INotificationService"/>, an in-app
/// <see cref="NotificationLog"/> row per recipient and channel, and a SignalR event with ids only. Addresses never
/// reach a log line; a failed email is recorded in its row and logged by ids.
/// </summary>
public class ModerationNotifier(
    IAppDbContext db, INotificationService email, IRealtimeNotifier realtime, TimeProvider clock, ILogger<ModerationNotifier> logger)
{
    public const string DecisionIssuedEvent = "ModerationDecisionIssued";
    public const string AppealDecidedEvent = "ModerationAppealDecided";
    public const string ReportResolvedEvent = "ReportResolved";

    public async Task DecisionIssuedAsync(ModerationDecision decision, Artist creator, StatementOfReasonsResponse statement, CancellationToken ct)
    {
        if (decision.Action == ModerationAction.Dismiss) return;
        string subject = $"A moderation decision about your {Describe(statement.TargetType)} \"{statement.TargetTitle}\"";
        string body =
            $"<p>We {ActionVerb(decision.Action)} your {Describe(statement.TargetType)} \"{WebUtility.HtmlEncode(statement.TargetTitle)}\".</p>" +
            $"<p><strong>Ground:</strong> {WebUtility.HtmlEncode(statement.GroundText)}</p>" +
            $"<p><strong>Facts:</strong> {WebUtility.HtmlEncode(statement.FactsAndCircumstances)}</p>" +
            $"<p>{WebUtility.HtmlEncode(statement.RedressInfo)}</p>";
        await SendAsync(creator.Email, subject, body, NotificationRecipientType.Artist, creator.Id, decision.Id, ct);
        if (creator.UserId is Guid userId)
            await realtime.NotifyUserAsync(userId, DecisionIssuedEvent, new { decisionId = decision.Id }, ct);
        decision.MarkCreatorNotified(clock.GetUtcNow().UtcDateTime);
    }

    public async Task ReportResolvedAsync(ContentReport report, ModerationDecision decision, CancellationToken ct)
    {
        string outcome = decision.Action == ModerationAction.Dismiss
            ? "We reviewed it and took no action."
            : "We reviewed it and acted on it.";
        string subject = "We've reviewed your report";
        string body = $"<p>Thank you for your report. {outcome}</p><p>{ModerationWording.Placeholder} Reporter outcome wording.</p>";
        if (report.ReporterEmail is not null)
            await SendAsync(report.ReporterEmail, subject, body, NotificationRecipientType.Reporter, report.Id, decision.Id, ct);
        if (report.ReporterUserId is Guid userId)
            await realtime.NotifyUserAsync(userId, ReportResolvedEvent, new { reportId = report.Id }, ct);
        report.MarkReporterNotified(clock.GetUtcNow().UtcDateTime);
    }

    public async Task AppealDecidedAsync(ModerationAppeal appeal, Artist creator, StatementOfReasonsResponse statement, CancellationToken ct)
    {
        bool upheld = appeal.Status == AppealStatus.Upheld;
        string subject = upheld ? "Your appeal was upheld" : "Your appeal was not upheld";
        string body = upheld
            ? $"<p>We reversed our decision about \"{WebUtility.HtmlEncode(statement.TargetTitle)}\". It is back to how it was before.</p>"
            : $"<p>We reviewed your appeal about \"{WebUtility.HtmlEncode(statement.TargetTitle)}\" and the decision stands.</p>";
        if (appeal.OutcomeNote is not null) body += $"<p>{WebUtility.HtmlEncode(appeal.OutcomeNote)}</p>";
        await SendAsync(creator.Email, subject, body, NotificationRecipientType.Artist, creator.Id, appeal.DecisionId, ct);
        await realtime.NotifyUserAsync(appeal.AppealedByUserId, AppealDecidedEvent, new { appealId = appeal.Id, decisionId = appeal.DecisionId }, ct);
    }

    private async Task SendAsync(string? address, string subject, string body, NotificationRecipientType type, Guid recipientId, Guid decisionId, CancellationToken ct)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        db.NotificationLogs.Add(new NotificationLog
        {
            RecipientId = recipientId,
            RecipientType = type,
            Channel = NotificationChannel.InApp,
            Subject = subject,
            Body = body,
            SentAt = now,
            IsSuccess = true,
        });
        if (string.IsNullOrWhiteSpace(address)) return;

        bool sent = false;
        try
        {
            await email.SendEmailAsync(address, subject, body, ct);
            sent = true;
        }
        catch (Exception ex)
        {
            // The exception is not logged: a mail error's message can contain the address (no PII in logs).
            logger.LogWarning("Moderation email failed for {RecipientType} {RecipientId} (decision {DecisionId}): {ErrorType}",
                type, recipientId, decisionId, ex.GetType().Name);
        }
        db.NotificationLogs.Add(new NotificationLog
        {
            RecipientId = recipientId,
            RecipientType = type,
            Channel = NotificationChannel.Email,
            Subject = subject,
            Body = body,
            SentAt = now,
            IsSuccess = sent,
        });
    }

    private static string Describe(string targetType) => targetType switch
    {
        nameof(ModerationTargetType.CreatorProfile) => "creator profile",
        _ => targetType.ToLowerInvariant(),
    };

    private static string ActionVerb(ModerationAction action) => action switch
    {
        ModerationAction.Hide => "hid",
        ModerationAction.TakeDown => "removed",
        ModerationAction.Suspend => "suspended",
        _ => "issued a warning about",
    };
}

/// <summary>
/// Signals for the admin queue (risk-areas P5.2). Each needs its thresholds configured (unset by default, F14); a
/// signal raises at most one open flag per target and never acts on its own.
/// </summary>
public class ModerationSignals(IAppDbContext db, IOptions<ModerationOptions> options, TimeProvider clock)
{
    public async Task<ModerationFlag?> AfterStrikeAsync(Guid creatorArtistId, CancellationToken ct)
    {
        StrikeSignalOptions o = options.Value.RepeatOffender;
        if (o.WindowDays is not int days || o.ThresholdStrikes is not int threshold || threshold <= 0) return null;
        DateTime now = clock.GetUtcNow().UtcDateTime;
        DateTime since = now.AddDays(-days);
        // Called after the decision is saved, so the count includes it.
        int strikes = await db.ModerationDecisions.CountAsync(d => d.CreatorArtistId == creatorArtistId && d.CountsAsStrike && d.DecidedAt >= since, ct);
        if (strikes < threshold) return null;
        return await RaiseOnceAsync(ModerationFlagType.RepeatOffenderThreshold, ModerationTargetType.CreatorProfile, creatorArtistId,
            $"{strikes} strikes in {days} days (threshold {threshold}).", now, ct);
    }

    public async Task<ModerationFlag?> AfterDismissalAsync(ContentReport report, CancellationToken ct)
    {
        ReporterAbuseOptions o = options.Value.ReporterAbuse;
        if (o.WindowDays is not int days || o.ThresholdDismissed is not int threshold || threshold <= 0) return null;
        DateTime now = clock.GetUtcNow().UtcDateTime;
        DateTime since = now.AddDays(-days);
        int dismissed;
        string who;
        if (report.ReporterUserId is Guid userId)
        {
            dismissed = await db.ContentReports.CountAsync(r => r.ReporterUserId == userId && r.Status == ContentReportStatus.Dismissed && r.CreatedAt >= since, ct);
            who = $"Reporter account {userId}";
        }
        else if (report.DeviceHash.Length > 0)
        {
            dismissed = await db.ContentReports.CountAsync(r => r.ReporterUserId == null && r.DeviceHash == report.DeviceHash
                                                             && r.Status == ContentReportStatus.Dismissed && r.CreatedAt >= since, ct);
            who = "An anonymous reporter's device";
        }
        else
        {
            return null;
        }
        if (dismissed < threshold) return null;
        return await RaiseOnceAsync(ModerationFlagType.ReporterAbuse, ModerationTargetType.Report, report.Id,
            $"{who} has {dismissed} dismissed reports in {days} days (threshold {threshold}).", now, ct);
    }

    private async Task<ModerationFlag?> RaiseOnceAsync(ModerationFlagType type, ModerationTargetType targetType, Guid targetId, string detail, DateTime now, CancellationToken ct)
    {
        bool open = await db.ModerationFlags.AnyAsync(f => f.Type == type && f.TargetType == targetType && f.TargetId == targetId
                                                           && f.Status == ModerationFlagStatus.Open, ct);
        if (open) return null;
        ModerationFlag flag = new(type, targetType, targetId, detail, now);
        db.ModerationFlags.Add(flag);
        return flag;
    }
}

/// <summary>
/// Protected-name screening (risk-areas P5.1): an exact match of a creator's normalised display name against the
/// protected list raises one open <c>ProtectedNameMatch</c> flag. It never blocks. Runs on a creator rename, on a
/// creator's publish, and over every creator when an admin adds a name.
/// </summary>
public static class ProtectedNameScreen
{
    public static async Task<ModerationFlag?> ScreenCreatorAsync(IAppDbContext db, Artist artist, DateTime now, CancellationToken ct)
    {
        string normalized = NameNormalizer.Normalize($"{artist.FirstName} {artist.LastName}");
        if (normalized.Length == 0) return null;
        string? match = await db.ProtectedNames.AsNoTracking().Where(p => p.NormalizedName == normalized).Select(p => p.DisplayName).FirstOrDefaultAsync(ct);
        return match is null ? null : await FlagAsync(db, artist.Id, match, now, ct);
    }

    public static async Task<ModerationFlag?> FlagAsync(IAppDbContext db, Guid artistId, string protectedDisplayName, DateTime now, CancellationToken ct)
    {
        bool open = await db.ModerationFlags.AnyAsync(f => f.Type == ModerationFlagType.ProtectedNameMatch && f.TargetType == ModerationTargetType.CreatorProfile
                                                           && f.TargetId == artistId && f.Status == ModerationFlagStatus.Open, ct);
        if (open) return null;
        ModerationFlag flag = new(ModerationFlagType.ProtectedNameMatch, ModerationTargetType.CreatorProfile, artistId,
            $"Creator name matches the protected name \"{protectedDisplayName}\".", now);
        db.ModerationFlags.Add(flag);
        return flag;
    }
}
