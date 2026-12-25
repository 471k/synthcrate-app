using MediatR;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Common.Behaviors;

/// <summary>
/// D68 (PD191, SE11): stops a command marked <see cref="IRequiresConfirmedEmail"/> while the caller's email isn't
/// confirmed. Reads the database, never the token: a token issued before the link was opened still says "not confirmed", and
/// the other way round nobody can bring a claim of their own. Admins pass. Runs after ValidationBehavior; the ownership
/// guard in each handler stays.
/// </summary>
public class ConfirmedEmailBehavior<TRequest, TResponse>(ICurrentUser currentUser, IIdentityService identity)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        if (request is IRequiresConfirmedEmail
            && currentUser.Role != "admin"
            && !await identity.IsEmailConfirmedAsync(currentUser.UserId, ct))
        {
            throw new EmailNotConfirmedException();
        }

        return await next(ct);
    }
}
