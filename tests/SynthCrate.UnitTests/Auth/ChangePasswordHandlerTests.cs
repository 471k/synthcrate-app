using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SynthCrate.Application.Account;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

public class ChangePasswordHandlerTests
{
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IAccountProofVerifier _verifier = Substitute.For<IAccountProofVerifier>();
    private readonly IEmailRenderer _renderer = Substitute.For<IEmailRenderer>();
    private readonly INotificationService _notifications = Substitute.For<INotificationService>();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _sessionId = Guid.NewGuid();

    public ChangePasswordHandlerTests()
    {
        // The substitute verifier runs the password check it is given, as the real one does once not locked out.
        _verifier.ConfirmWithPasswordAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(async call =>
            {
                Func<CancellationToken, Task<bool>> holds = call.ArgAt<Func<CancellationToken, Task<bool>>>(1);
                if (!await holds(default)) throw new BusinessRuleViolationException(call.ArgAt<string>(2));
            });
        _identity.CheckPasswordAsync(_userId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private ChangePasswordHandler CreateSut() => new(
        _identity, _verifier, new FakeCurrentUser(_userId, "listener") { SessionId = _sessionId },
        new AccountNotices(_renderer, _notifications, NullLogger<AccountNotices>.Instance));

    [Fact]
    public async Task Handle_ValidChange_DoesNotThrow()
    {
        _identity.ChangePasswordAsync(_userId, "OldPass1!", "NewPass2!", _sessionId, Arg.Any<CancellationToken>())
                 .Returns((true, Array.Empty<string>()));

        Func<Task> act = () => CreateSut().Handle(
            new ChangePasswordCommand(_userId, "OldPass1!", "NewPass2!"), default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_IdentityFailure_ThrowsBusinessRuleViolationException()
    {
        _identity.ChangePasswordAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
                 .Returns((false, new[] { "Passwords must have at least one non alphanumeric character." }));

        Func<Task> act = () => CreateSut().Handle(
            new ChangePasswordCommand(_userId, "OldPass1!", "NewPass2!"), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>()
            .WithMessage("Passwords must have at least one non alphanumeric character.");
    }

    [Fact]
    public async Task Handle_CallsIdentityServiceWithCorrectIds()
    {
        _identity.ChangePasswordAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
                 .Returns((true, Array.Empty<string>()));

        await CreateSut().Handle(new ChangePasswordCommand(_userId, "Old1!", "New2@"), default);

        await _identity.Received(1).ChangePasswordAsync(_userId, "Old1!", "New2@", _sessionId, Arg.Any<CancellationToken>());
    }

    // ── D53 (A4): the current password goes through the account's lockout first ──

    [Fact]
    public async Task AWrongCurrentPassword_Is422_IncorrectPassword_AndChangesNothing()
    {
        _identity.CheckPasswordAsync(_userId, "Wrong!", Arg.Any<CancellationToken>()).Returns(false);

        Func<Task> act = () => CreateSut().Handle(new ChangePasswordCommand(_userId, "Wrong!", "NewPass2!"), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("Incorrect password.");
        await _verifier.Received(1).ConfirmWithPasswordAsync(
            _userId, Arg.Any<Func<CancellationToken, Task<bool>>>(), "Incorrect password.", Arg.Any<CancellationToken>());
        await _identity.DidNotReceiveWithAnyArgs().ChangePasswordAsync(default, default!, default!, default, default);
    }

    [Fact]
    public async Task WhileLockedOut_It429s_AndChangesNothing()
    {
        _verifier.ConfirmWithPasswordAsync(default, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new TooManyAttemptsException(AccountProofVerifier.LockedOutMessage, TimeSpan.FromMinutes(15)));

        Func<Task> act = () => CreateSut().Handle(new ChangePasswordCommand(_userId, "OldPass1!", "NewPass2!"), default);

        await act.Should().ThrowAsync<TooManyAttemptsException>();
        await _identity.DidNotReceiveWithAnyArgs().ChangePasswordAsync(default, default!, default!, default, default);
    }
}
