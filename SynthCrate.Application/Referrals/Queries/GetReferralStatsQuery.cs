using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Referrals.Queries;

public record GetReferralStatsQuery(Guid StudioId) : IRequest<ReferralStatsResponse>;

public class GetReferralStatsHandler(IAppDbContext db, IDormantStudioContext dormantStudio)
    : IRequestHandler<GetReferralStatsQuery, ReferralStatsResponse>
{
    public async Task<ReferralStatsResponse> Handle(GetReferralStatsQuery query, CancellationToken ct)
    {
        // Dormant: the caller's studio by Studio.OwnerEmail (IDormantStudioContext), not a tenant claim.
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);

        if (query.StudioId != studioId)
            throw new NotFoundException(nameof(Studio), query.StudioId);

        ReferralCode? active = await db.ReferralCodes
            .Where(r => r.StudioId == query.StudioId && r.IsActive)
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync(ct);

        // Aggregate redemptions across ALL codes for this studio so the count
        // does not reset to zero when a new code is generated.
        List<Guid> allCodeIds = await db.ReferralCodes
            .Where(r => r.StudioId == query.StudioId)
            .Select(r => r.Id)
            .ToListAsync(ct);

        List<ReferralRedemption> redemptions = await db.ReferralRedemptions
            .Where(r => allCodeIds.Contains(r.ReferralCodeId))
            .ToListAsync(ct);

        return new ReferralStatsResponse(
            active?.Code,
            redemptions.Count,
            redemptions.Count(r => r.DiscountApplied),
            redemptions.Count(r => r.ReferrerRewardApplied));
    }
}

public class GetReferralStatsValidator : AbstractValidator<GetReferralStatsQuery>
{
    public GetReferralStatsValidator()
    {
        RuleFor(x => x.StudioId).NotEmpty();
    }
}
