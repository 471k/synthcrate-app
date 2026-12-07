using FluentValidation;
using MediatR;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account.Commands;

/// <summary>
/// D51 (AS3): a nonce to start Google sign-in with, so the ID token that comes back is tied to this user, this
/// action and this request. Always for the current user. The nonce is never logged.
/// </summary>
public record IssueReauthNonceCommand(string Action) : IRequest<ReauthNonceResponse>;

public class IssueReauthNonceHandler(ICurrentUser currentUser, IReauthProofService proofs)
    : IRequestHandler<IssueReauthNonceCommand, ReauthNonceResponse>
{
    public async Task<ReauthNonceResponse> Handle(IssueReauthNonceCommand command, CancellationToken ct)
    {
        (string nonce, DateTime expiresAt) = await proofs.IssueNonceAsync(currentUser.UserId, command.Action, ct);
        return new ReauthNonceResponse(nonce, expiresAt);
    }
}

public class IssueReauthNonceValidator : AbstractValidator<IssueReauthNonceCommand>
{
    public IssueReauthNonceValidator() =>
        RuleFor(x => x.Action).Must(AccountActions.IsKnown).WithMessage(AccountActions.UnknownActionMessage);
}
