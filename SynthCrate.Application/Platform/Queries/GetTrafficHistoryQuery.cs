using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Application.Platform.Queries;

/// <summary>
/// Reads TrafficDailyAggregate — no IgnoreQueryFilters() needed, this entity carries no query
/// filter at all (see decision §2.2 / architecture.md), so this is a plain cross-tenant read.
/// Aggregated across all studios (platform-wide trend), grouped by day and guest-vs-role.
/// </summary>
public record GetTrafficHistoryQuery(int Days = 30) : IRequest<TrafficHistoryResponse>;

public class GetTrafficHistoryHandler(IAppDbContext db)
    : IRequestHandler<GetTrafficHistoryQuery, TrafficHistoryResponse>
{
    public async Task<TrafficHistoryResponse> Handle(GetTrafficHistoryQuery query, CancellationToken ct)
    {
        int days = Math.Clamp(query.Days, 1, 90);
        DateOnly since = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-days));

        List<TrafficDailyAggregate> rows = await db.TrafficDailyAggregates
            .AsNoTracking()
            .Where(t => t.Date >= since)
            .ToListAsync(ct);

        List<TrafficHistoryDataPoint> dataPoints = rows
            .GroupBy(r => r.Date)
            .OrderBy(g => g.Key)
            .Select(g => new TrafficHistoryDataPoint(
                Date: g.Key,
                GuestCount: g.Where(r => r.Role is null).Sum(r => r.VisitCount),
                ListenerCount: g.Where(r => r.Role == "listener").Sum(r => r.VisitCount),
                CreatorCount: g.Where(r => r.Role == "creator").Sum(r => r.VisitCount),
                LabelManagerCount: g.Where(r => r.Role == "label_manager").Sum(r => r.VisitCount),
                AdminCount: g.Where(r => r.Role == "admin").Sum(r => r.VisitCount)))
            .ToList();

        return new TrafficHistoryResponse(days, dataPoints);
    }
}

public class GetTrafficHistoryValidator : AbstractValidator<GetTrafficHistoryQuery>
{
    public GetTrafficHistoryValidator() => RuleFor(x => x.Days).InclusiveBetween(1, 90);
}
