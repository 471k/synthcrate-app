using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Plays;

namespace SynthCrate.Application.Plays;

/// <summary>
/// How exact reason codes fold into the categories a creator sees (risk-areas P4.7). Coarse on purpose: the exact
/// thresholds and rules stay private so they cannot be tuned against; admins see the exact codes.
/// </summary>
public static class PlayExclusionCategories
{
    public static readonly PlayExclusionReason[] Automated =
    [
        PlayExclusionReason.BotUserAgent, PlayExclusionReason.HeadlessClient, PlayExclusionReason.VelocityAccount,
        PlayExclusionReason.VelocityDevice, PlayExclusionReason.VelocityIpRange, PlayExclusionReason.TokenReplay,
        PlayExclusionReason.ImplausibleTiming,
    ];

    public static readonly PlayExclusionReason[] ChartOnly = [PlayExclusionReason.AnonymousNotCounted, PlayExclusionReason.EmbedNotCounted];
}

/// <summary>
/// A creator's play counts for one of their tracks (risk-areas P4.7), from the daily aggregates. Ownership guard:
/// another creator gets 404, an admin passes.
/// </summary>
public record GetTrackStatsQuery(Guid TrackId) : IRequest<TrackStatsResponse>;

public class GetTrackStatsHandler(IAppDbContext db, ICurrentUser currentUser) : IRequestHandler<GetTrackStatsQuery, TrackStatsResponse>
{
    public async Task<TrackStatsResponse> Handle(GetTrackStatsQuery query, CancellationToken ct)
    {
        await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, query.TrackId, currentUser, ct);

        List<TrackPlayDailyAggregate> days = await db.TrackPlayDailyAggregates.AsNoTracking()
            .Where(a => a.TrackId == query.TrackId).ToListAsync(ct);
        Dictionary<PlayExclusionReason, int> reasons = await PlayStats.ExclusionTotalsAsync(db, query.TrackId, ct);
        int Sum(params PlayExclusionReason[] keys) => keys.Sum(k => reasons.GetValueOrDefault(k));

        List<DateOnly> allDays = days.Select(d => d.Date).Concat(await db.PlayExclusionDailyAggregates.AsNoTracking()
            .Where(a => a.TrackId == query.TrackId).Select(a => a.Date).ToListAsync(ct)).ToList();
        return new TrackStatsResponse(
            query.TrackId,
            days.Sum(d => d.QualifiedPlays),
            days.Sum(d => d.ChartEligiblePlays),
            Sum(PlayExclusionCategories.Automated),
            Sum(PlayExclusionReason.DuplicateWithinWindow),
            Sum(PlayExclusionReason.SelfPlay),
            Sum(PlayExclusionReason.BelowThreshold),
            Sum(PlayExclusionCategories.ChartOnly),
            Sum(PlayExclusionReason.TrackNotVisible),
            allDays.Count == 0 ? null : allDays.Min(),
            allDays.Count == 0 ? null : allDays.Max());
    }
}

public class GetTrackStatsValidator : AbstractValidator<GetTrackStatsQuery>
{
    public GetTrackStatsValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

/// <summary>Admin: excluded plays per exact reason code for one track (risk-areas P4.7), for answering disputes.</summary>
public record GetTrackPlayExclusionsQuery(Guid TrackId) : IRequest<TrackPlayExclusionsResponse>;

public class GetTrackPlayExclusionsHandler(IAppDbContext db) : IRequestHandler<GetTrackPlayExclusionsQuery, TrackPlayExclusionsResponse>
{
    public async Task<TrackPlayExclusionsResponse> Handle(GetTrackPlayExclusionsQuery query, CancellationToken ct)
    {
        bool exists = await db.Tracks.AsNoTracking().AnyAsync(t => t.Id == query.TrackId, ct);
        if (!exists) throw new NotFoundException(nameof(Track), query.TrackId);

        List<TrackPlayDailyAggregate> days = await db.TrackPlayDailyAggregates.AsNoTracking()
            .Where(a => a.TrackId == query.TrackId).ToListAsync(ct);
        Dictionary<PlayExclusionReason, int> reasons = await PlayStats.ExclusionTotalsAsync(db, query.TrackId, ct);
        return new TrackPlayExclusionsResponse(
            query.TrackId,
            days.Sum(d => d.QualifiedPlays),
            days.Sum(d => d.ChartEligiblePlays),
            reasons.OrderByDescending(r => r.Value).ThenBy(r => r.Key.ToString())
                .Select(r => new PlayExclusionCountResponse(r.Key.ToString(), r.Value)).ToList());
    }
}

public class GetTrackPlayExclusionsValidator : AbstractValidator<GetTrackPlayExclusionsQuery>
{
    public GetTrackPlayExclusionsValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

internal static class PlayStats
{
    public static async Task<Dictionary<PlayExclusionReason, int>> ExclusionTotalsAsync(IAppDbContext db, Guid trackId, CancellationToken ct)
    {
        var rows = await db.PlayExclusionDailyAggregates.AsNoTracking()
            .Where(a => a.TrackId == trackId)
            .GroupBy(a => a.Reason)
            .Select(g => new { Reason = g.Key, Count = g.Sum(a => a.Count) })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Reason, r => r.Count);
    }
}
