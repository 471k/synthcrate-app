using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Platform.Commands;

public record DeactivateReferralCodeCommand(Guid ReferralCodeId) : IRequest, IAuditableCommand
{
    public string AuditAction => AuditActions.ReferralCodeDeactivated;
    public string AuditTargetType => AuditTargetTypes.ReferralCode;
    public Guid AuditTargetId => ReferralCodeId;
}

public class DeactivateReferralCodeHandler(IAppDbContext db)
    : IRequestHandler<DeactivateReferralCodeCommand>
{
    public async Task Handle(DeactivateReferralCodeCommand command, CancellationToken ct)
    {
        // IgnoreQueryFilters approved: usage #6 — referral deactivation cross-tenant, AdminOnly. See architecture.md.
        Domain.Entities.ReferralCode code = await db.ReferralCodes
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.Id == command.ReferralCodeId, ct)
            ?? throw new NotFoundException(nameof(Domain.Entities.ReferralCode), command.ReferralCodeId);

        code.IsActive = false;

        await db.SaveChangesAsync(ct);
    }
}

public class DeactivateReferralCodeValidator : AbstractValidator<DeactivateReferralCodeCommand>
{
    public DeactivateReferralCodeValidator()
    {
        RuleFor(x => x.ReferralCodeId).NotEmpty();
    }
}
