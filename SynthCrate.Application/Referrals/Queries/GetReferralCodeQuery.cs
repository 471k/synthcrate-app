using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Referrals.Commands;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Referrals.Queries;

public record GetReferralCodeQuery(Guid StudioId) : IRequest<ReferralCodeResponse?>;

public class GetReferralCodeHandler(IAppDbContext db, IDormantStudioContext dormantStudio, IAppSettings appSettings)
    : IRequestHandler<GetReferralCodeQuery, ReferralCodeResponse?>
{
    public async Task<ReferralCodeResponse?> Handle(GetReferralCodeQuery query, CancellationToken ct)
    {
        // Dormant: the caller's studio by Studio.OwnerEmail (IDormantStudioContext), not a tenant claim.
        Guid studioId = await dormantStudio.RequireStudioIdAsync(ct);

        if (query.StudioId != studioId)
            throw new NotFoundException(nameof(Studio), query.StudioId);

        ReferralCode? code = await db.ReferralCodes
            .Where(r => r.StudioId == query.StudioId && r.IsActive)
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync(ct);

        return code is null ? null : GenerateReferralCodeHandler.Map(code, appSettings.BaseUrl);
    }
}

public class GetReferralCodeValidator : AbstractValidator<GetReferralCodeQuery>
{
    public GetReferralCodeValidator()
    {
        RuleFor(x => x.StudioId).NotEmpty();
    }
}
