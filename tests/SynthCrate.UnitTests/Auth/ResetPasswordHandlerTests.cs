using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SynthCrate.Application.Account;
using SynthCrate.Application.Auth.SignIn;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Auth;

public class ResetPasswordHandlerTests
{
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();

    private readonly ISignInAttempts _attempts = Substitute.For<ISignInAttempts>();
    private readonly IEmailRenderer _renderer = Substitute.For<IEmailRenderer>();
    private readonly INotificationService _notifications = Substitute.For<INotificationService>();

    private ResetPasswordHandler CreateSut() => new(
        _identity, _attempts, new AccountNotices(_renderer, _notifications, NullLogger<AccountNotices>.Instance));

    [Fact]
    public async Task Handle_ValidReset_DoesNotThrow()
    {
        _identity.ResetPasswordAsync("owner@test.com", "tok", "NewPass1!")
                 .Returns((true, Array.Empty<string>(), false));

        Func<Task> act = () => CreateSut().Handle(
            new ResetPasswordCommand(new ResetPasswordRequest("owner@test.com", "tok", "NewPass1!")), default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_TokenInvalid_ThrowsPasswordResetTokenInvalidException()
    {
        _identity.ResetPasswordAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
                 .Returns((false, new[] { "Invalid token." }, true));

        Func<Task> act = () => CreateSut().Handle(
            new ResetPasswordCommand(new ResetPasswordRequest("owner@test.com", "expired-tok", "NewPass1!")), default);

        await act.Should().ThrowAsync<PasswordResetTokenInvalidException>();
    }

    [Fact]
    public async Task Handle_PasswordPolicyFailure_ThrowsBusinessRuleViolationException()
    {
        _identity.ResetPasswordAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
                 .Returns((false, new[] { "Passwords must have at least one digit." }, false));

        Func<Task> act = () => CreateSut().Handle(
            new ResetPasswordCommand(new ResetPasswordRequest("owner@test.com", "tok", "weakpassword")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>()
            .WithMessage("Passwords must have at least one digit.");
    }
}
