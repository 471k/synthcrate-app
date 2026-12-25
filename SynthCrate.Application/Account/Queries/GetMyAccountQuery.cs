using FluentValidation;
using MediatR;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account.Queries;

/// <summary>
/// D51 (AS7): the caller's own account: its email and whether it is confirmed (D68), whether it has a password, and how it signs in. Always the
/// current user: the query takes no id. The provider's account id is never returned.
/// </summary>
public record GetMyAccountQuery : IRequest<MyAccountResponse>;

public class GetMyAccountHandler(ICurrentUser currentUser, IIdentityService identity)
    : IRequestHandler<GetMyAccountQuery, MyAccountResponse>
{
    public const string PasswordMethod = "password";

    /// <summary>The providers the app signs in with, in the order they are listed.</summary>
    private static readonly string[] KnownProviders = ["google", "apple"];

    public async Task<MyAccountResponse> Handle(GetMyAccountQuery query, CancellationToken ct)
    {
        Guid userId = currentUser.UserId;
        string? email = await identity.GetUserEmailAsync(userId, ct);
        if (email is null) throw new NotFoundException("User", userId);

        bool hasPassword = await identity.HasPasswordAsync(userId, ct);
        IReadOnlyList<string> providers = await identity.GetLoginProvidersAsync(userId, ct);

        List<string> methods = [];
        if (hasPassword) methods.Add(PasswordMethod);
        methods.AddRange(KnownProviders.Where(providers.Contains));
        return new MyAccountResponse(email, hasPassword, methods, await identity.IsEmailConfirmedAsync(userId, ct));
    }
}

/// <summary>Nothing to check: the query has no input. Present because every endpoint has a validator.</summary>
public class GetMyAccountValidator : AbstractValidator<GetMyAccountQuery>;
