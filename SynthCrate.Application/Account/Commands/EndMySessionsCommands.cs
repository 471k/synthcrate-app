using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account.Commands;

/// <summary>
/// D68 (SE5, SE6): signs one of the caller's own devices out. These are always the caller's own rows, so this doesn't
/// use <c>OwnershipGuard</c>, which lets an admin through: another user's session is 404 for everyone, admins included
/// (Decisions Log, an exception to rule 1). A session of the caller's that has already ended is fine.
/// </summary>
public record EndMySessionCommand(Guid SessionId) : IRequest;

public class EndMySessionHandler(IAppDbContext db, ICurrentUser currentUser, IUserSessionService sessions)
    : IRequestHandler<EndMySessionCommand>
{
    public async Task Handle(EndMySessionCommand command, CancellationToken ct)
    {
        Guid userId = currentUser.UserId;
        bool mine = await db.UserSessions.AnyAsync(s => s.Id == command.SessionId && s.UserId == userId, ct);
        if (!mine) throw new NotFoundException("Session", command.SessionId);
        await sessions.EndAsync(userId, command.SessionId, SessionEndReason.SignedOutElsewhere, ct);
    }
}

public class EndMySessionValidator : AbstractValidator<EndMySessionCommand>
{
    public EndMySessionValidator()
    {
        RuleFor(x => x.SessionId).NotEmpty();
    }
}

/// <summary>D68 (SE6): signs the caller out everywhere except on this device.</summary>
public record EndMyOtherSessionsCommand : IRequest;

public class EndMyOtherSessionsHandler(ICurrentUser currentUser, IUserSessionService sessions)
    : IRequestHandler<EndMyOtherSessionsCommand>
{
    public Task Handle(EndMyOtherSessionsCommand command, CancellationToken ct) =>
        sessions.EndAllAsync(currentUser.UserId, SessionEndReason.SignedOutElsewhere, currentUser.SessionId, ct);
}

/// <summary>Nothing to check: the command has no input. Present because every endpoint has a validator.</summary>
public class EndMyOtherSessionsValidator : AbstractValidator<EndMyOtherSessionsCommand>;
