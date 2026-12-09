using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SynthCrate.Application.Account;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Application.Common;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Account;

/// <summary>
/// D51 (PD113): setting a password on an account that has none. Only such an account, only once its proof holds, and
/// only a password the policy accepts; the audit row keeps the method, never the password or the proof.
/// </summary>
public class SetPasswordHandlerTests
{
    private const string Email = "gia@test.local";
    private const string NewPassword = "Brand-new-Passw0rd";

    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IAccountProofVerifier _verifier = Substitute.For<IAccountProofVerifier>();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Client();
    private readonly IEmailRenderer _renderer = Substitute.For<IEmailRenderer>();
    private readonly INotificationService _notifications = Substitute.For<INotificationService>();

    public SetPasswordHandlerTests()
    {
        _identity.GetUserEmailAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(Email);
        _identity.HasPasswordAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(false);
        _identity.ValidatePasswordAsync(_user.UserId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<string>());
        _identity.AddPasswordAsync(_user.UserId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((true, Array.Empty<string>()));
        _renderer.RenderPasswordAddedNotice().Returns("<p>notice</p>");
    }

    private SetPasswordHandler CreateSut() =>
        new(_user, _identity, _verifier, _renderer, _notifications, NullLogger<SetPasswordHandler>.Instance);

    private static SetPasswordCommand WithGoogle(string password = NewPassword) => new(new SetPasswordRequest(password, "google-id-token"));

    private static SetPasswordCommand WithLink(string password = NewPassword) => new(new SetPasswordRequest(password, null, "link-token"));

    [Theory]
    [InlineData(true, "google")]
    [InlineData(false, "email-link")]
    public async Task OnceTheProofHolds_ThePasswordIsSet_AndTheMethodIsRecorded(bool google, string method)
    {
        SetPasswordCommand command = google ? WithGoogle() : WithLink();

        await CreateSut().Handle(command, default);

        Received.InOrder(() =>
        {
            _verifier.VerifyPasswordlessAsync(
                _user.UserId, Email, "set-password",
                Arg.Is<AccountProof>(p => p.Password == null && (p.GoogleIdToken == "google-id-token") == google && (p.ConfirmationToken == "link-token") != google),
                Arg.Any<CancellationToken>());
            _identity.AddPasswordAsync(_user.UserId, NewPassword, Arg.Any<CancellationToken>());
        });
        (command.UserId, command.AuditTargetId, command.AuditAction, command.AuditTargetType, command.Method)
            .Should().Be((_user.UserId, _user.UserId, "account.password_set", "User", method));

        string metadata = AuditMetadataBuilder.Build(command);
        metadata.Should().Be($"{{\"method\":\"{method}\"}}");
        metadata.Should().NotContain(NewPassword);
    }

    [Fact]
    public async Task AnAccountThatAlreadyHasAPassword_IsRefused_BeforeAnyProofIsLookedAt()
    {
        _identity.HasPasswordAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(true);

        Func<Task> act = () => CreateSut().Handle(WithGoogle(), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(SetPasswordHandler.AlreadyHasPasswordMessage);
        await _verifier.DidNotReceiveWithAnyArgs().VerifyPasswordlessAsync(default, default!, default!, default!, default);
        await _identity.DidNotReceiveWithAnyArgs().AddPasswordAsync(default, default!, default);
    }

    [Fact]
    public async Task ARefusedProof_SetsNoPassword()
    {
        _verifier.VerifyPasswordlessAsync(default, default!, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new BusinessRuleViolationException(AccountProofVerifier.FailureMessage));
        SetPasswordCommand command = WithLink();

        Func<Task> act = () => CreateSut().Handle(command, default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(AccountProofVerifier.FailureMessage);
        await _identity.DidNotReceiveWithAnyArgs().AddPasswordAsync(default, default!, default);
        command.Method.Should().BeEmpty();
    }

    [Fact]
    public async Task APasswordThePolicyRefuses_IsRefused_WithoutUsingUpTheProof()
    {
        _identity.ValidatePasswordAsync(_user.UserId, "weakpassword1A", Arg.Any<CancellationToken>())
            .Returns(new[] { "Passwords must have at least one non alphanumeric character." });

        Func<Task> act = () => CreateSut().Handle(WithLink("weakpassword1A"), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("Passwords must have at least one non alphanumeric character.");
        await _verifier.DidNotReceiveWithAnyArgs().VerifyPasswordlessAsync(default, default!, default!, default!, default);
        await _identity.DidNotReceiveWithAnyArgs().AddPasswordAsync(default, default!, default);
    }

    [Fact]
    public async Task WhenIdentityRefusesThePassword_ItsReasonIsReturned_AndNothingIsRecorded()
    {
        _identity.AddPasswordAsync(_user.UserId, NewPassword, Arg.Any<CancellationToken>())
            .Returns((false, new[] { "User already has a password set." }));
        SetPasswordCommand command = WithGoogle();

        Func<Task> act = () => CreateSut().Handle(command, default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("User already has a password set.");
        command.Method.Should().BeEmpty();
    }

    [Fact]
    public async Task AMissingAccount_Is404()
    {
        _identity.GetUserEmailAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns((string?)null);

        Func<Task> act = () => CreateSut().Handle(WithGoogle(), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ── The notice (D53, A1) ────────────────────────────────────────────────────

    [Fact]
    public async Task OnceThePasswordIsSet_ANoticeGoesToTheAccountsAddress_Once()
    {
        await CreateSut().Handle(WithGoogle(), default);

        Received.InOrder(() =>
        {
            _identity.AddPasswordAsync(_user.UserId, NewPassword, Arg.Any<CancellationToken>());
            _notifications.SendEmailAsync(Email, SetPasswordHandler.NoticeSubject, "<p>notice</p>", Arg.Any<CancellationToken>());
        });
        await _notifications.ReceivedWithAnyArgs(1).SendEmailAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task WhenTheNoticeCannotBeSent_ThePasswordStaysSet_AndNothingIsThrown()
    {
        _notifications.SendEmailAsync(default!, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new InvalidOperationException("mail down"));
        SetPasswordCommand command = WithLink();

        await CreateSut().Handle(command, default);

        await _identity.Received(1).AddPasswordAsync(_user.UserId, NewPassword, Arg.Any<CancellationToken>());
        command.Method.Should().Be("email-link");
    }

    [Fact]
    public async Task NoNotice_WhenThePasswordWasNotSet()
    {
        _identity.AddPasswordAsync(_user.UserId, NewPassword, Arg.Any<CancellationToken>())
            .Returns((false, new[] { "User already has a password set." }));

        Func<Task> act = () => CreateSut().Handle(WithGoogle(), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, default);
    }

    // ── Validator ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("google-id-token", null)]
    [InlineData(null, "link-token")]
    [InlineData("google-id-token", "")]
    public void Validator_AcceptsOneProof_AndAPasswordThatMeetsThePolicy(string? googleIdToken, string? confirmationToken) =>
        new SetPasswordValidator().ShouldBeValid(new SetPasswordCommand(new SetPasswordRequest(NewPassword, googleIdToken, confirmationToken)));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("google-id-token", "link-token")]
    public void Validator_RefusesNoProofOrBoth(string? googleIdToken, string? confirmationToken)
    {
        FluentValidation.Results.ValidationResult result = new SetPasswordValidator().ShouldFailOn(
            new SetPasswordCommand(new SetPasswordRequest(NewPassword, googleIdToken, confirmationToken)), "Request");

        result.Errors.Should().Contain(e => e.ErrorMessage == SetPasswordValidator.ExactlyOneMessage);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Short1A")]          // 7 characters
    [InlineData("nouppercase1")]
    [InlineData("NoDigitsHere")]
    public void Validator_AppliesTheHousePasswordPolicy(string password) =>
        new SetPasswordValidator().ShouldFailOn(new SetPasswordCommand(new SetPasswordRequest(password, "google-id-token")), "Request.NewPassword");

    [Fact]
    public void Validator_RefusesOverlongValues()
    {
        SetPasswordValidator validator = new();

        validator.ShouldFailOn(new SetPasswordCommand(new SetPasswordRequest("A1" + new string('p', 199), "google-id-token")), "Request.NewPassword");
        validator.ShouldFailOn(new SetPasswordCommand(new SetPasswordRequest(NewPassword, new string('g', 4097))), "Request.GoogleIdToken");
        validator.ShouldFailOn(new SetPasswordCommand(new SetPasswordRequest(NewPassword, null, new string('c', 513))), "Request.ConfirmationToken");
    }
}
