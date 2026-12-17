using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Plays;
using SynthCrate.Application.Uploads;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Previews;

/// <summary>
/// Issues a short-lived read link to a preview clip (PD141): a presigned GET on the private audio bucket, valid for
/// <c>Preview:UrlTtlSeconds</c> (300). Only a key under <c>audio/preview/</c> is ever signed, so an original can't be
/// served by this path even if a row were wrong. The URL is never logged.
/// </summary>
public static class PreviewLinks
{
    public static async Task<TrackPreviewResponse> IssueAsync(
        IAudioStorage audio, PreviewOptions options, PlayOptions plays, TimeProvider clock,
        string key, int startMs, int durationMs, int? trackDurationMs, CancellationToken ct)
    {
        TimeSpan ttl = TimeSpan.FromSeconds(options.UrlTtlSeconds);
        DateTime expiresAt = clock.GetUtcNow().UtcDateTime + ttl;
        string url = await audio.GeneratePresignedReadUrlAsync(key, ttl, ct);
        return new TrackPreviewResponse(url, expiresAt, startMs, durationMs, trackDurationMs, plays.MinListenSeconds * 1000);
    }

    /// <summary>A preview row the endpoints may sign: a key under the preview prefix, with a window.</summary>
    public static bool IsServable(string? key, int? startMs, int? durationMs) =>
        key is not null && key.StartsWith(AudioKeys.PreviewPrefix, StringComparison.Ordinal)
        && startMs is not null && durationMs is > 0;
}

// ── Public ──────────────────────────────────────────────────────────────────

/// <summary>
/// <c>GET /api/v1/tracks/{slug}/preview</c> (anonymous, <c>preview</c> rate limit): the preview of a publicly visible track
/// (the single visibility rule, so hidden, taken-down, unpublished, deleted and suspended answer 404 at once). 404 too
/// when the track has no preview, when previews are switched off (<c>Preview:Enabled</c>, PD143's kill switch) or when
/// audio storage is not configured.
/// </summary>
public record GetTrackPreviewQuery(string Slug) : IRequest<TrackPreviewResponse>;

public class GetTrackPreviewHandler(
    IAppDbContext db, IAudioStorage audio, IOptions<PreviewOptions> options, IOptions<PlayOptions> plays, TimeProvider clock)
    : IRequestHandler<GetTrackPreviewQuery, TrackPreviewResponse>
{
    public async Task<TrackPreviewResponse> Handle(GetTrackPreviewQuery query, CancellationToken ct)
    {
        PreviewOptions o = options.Value;
        if (!o.Enabled) throw new PreviewsOffException();
        if (!audio.IsConfigured) throw new NotFoundException("Preview", query.Slug);

        var row = await db.Tracks.AsNoTracking()
            .WherePubliclyVisible()
            .Where(t => t.Slug == query.Slug && t.PreviewObjectKey != null && t.PreviewBytes > 0)
            .Select(t => new { t.PreviewObjectKey, t.PreviewStartMs, t.PreviewDurationMs, t.DurationMs })
            .FirstOrDefaultAsync(ct);
        if (row is null || !PreviewLinks.IsServable(row.PreviewObjectKey, row.PreviewStartMs, row.PreviewDurationMs))
            throw new NotFoundException("Preview", query.Slug);

        return await PreviewLinks.IssueAsync(audio, o, plays.Value, clock, row.PreviewObjectKey!, row.PreviewStartMs!.Value,
            row.PreviewDurationMs!.Value, row.DurationMs, ct);
    }
}

public class GetTrackPreviewValidator : AbstractValidator<GetTrackPreviewQuery>
{
    public GetTrackPreviewValidator() =>
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(80).Matches("^[a-z0-9][a-z0-9-]*$")
            .WithMessage("A track address has lower-case letters, digits and hyphens only.");
}

// ── Creator ─────────────────────────────────────────────────────────────────

/// <summary>
/// <c>GET /api/v1/creator/tracks/{id}/preview</c> (<c>CreatorAndAbove</c>): the owner hears their own track's preview in any
/// state that has one, before publishing too. The ownership guard answers 404 to anyone else; an admin passes.
/// </summary>
public record GetCreatorTrackPreviewQuery(Guid TrackId) : IRequest<TrackPreviewResponse>;

public class GetCreatorTrackPreviewHandler(
    IAppDbContext db, ICurrentUser currentUser, IAudioStorage audio, IOptions<PreviewOptions> options, IOptions<PlayOptions> plays,
    TimeProvider clock)
    : IRequestHandler<GetCreatorTrackPreviewQuery, TrackPreviewResponse>
{
    public async Task<TrackPreviewResponse> Handle(GetCreatorTrackPreviewQuery query, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, query.TrackId, currentUser, ct);
        PreviewOptions o = options.Value;
        if (!o.Enabled) throw new PreviewsOffException();
        if (!audio.IsConfigured || !track.HasPreview
            || !PreviewLinks.IsServable(track.PreviewObjectKey, track.PreviewStartMs, track.PreviewDurationMs))
            throw new NotFoundException("Preview", query.TrackId);

        return await PreviewLinks.IssueAsync(audio, o, plays.Value, clock, track.PreviewObjectKey!, track.PreviewStartMs!.Value,
            track.PreviewDurationMs!.Value, track.DurationMs, ct);
    }
}

public class GetCreatorTrackPreviewValidator : AbstractValidator<GetCreatorTrackPreviewQuery>
{
    public GetCreatorTrackPreviewValidator() => RuleFor(x => x.TrackId).NotEmpty();
}
