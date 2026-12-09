using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SynthCrate.Application.Account;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Application.Common;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

public class RequestChangeEmailHandlerTests
{
    private const string AccountEmail = "gia@test.com";

    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IAccountProofVerifier _verifier = Substitute.For<IAccountProofVerifier>();
    private readonly IEmailRenderer _emailRenderer = Substitute.For<IEmailRenderer>();
    private readonly INotificationService _notifications = Substitute.For<INotificationService>();
    private readonly IAppSettings _appSettings = Substitute.For<IAppSettings>();
    private readonly ILogger<RequestChangeEmailHandler> _logger = Substitute.For<ILogger<RequestChangeEmailHandler>>();
    private readonly Guid _userId = Guid.NewGuid();

    public RequestChangeEmailHandlerTests()
    {
        _appSettings.BaseUrl.Returns("https://synthcrate.test");
        // The tests written before D51 are about an account with a password.
        _identity.HasPasswordAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);
        _identity.CheckPasswordAsync(_userId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        // The substitute verifier runs the password check it is given, as the real one does when not locked out (D53, A4).
        _verifier.ConfirmWithPasswordAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(async call =>
            {
                if (!await call.ArgAt<Func<CancellationToken, Task<bool>>>(1)(default))
                    throw new BusinessRuleViolationException(call.ArgAt<string>(2));
            });
    }

    private RequestChangeEmailHandler CreateSut() =>
        new(_identity, _verifier, _emailRenderer, _notifications, _appSettings, _logger);

    /// <summary>The account has no password; it has a stored Google login unless <paramref name="providers"/> says otherwise.</summary>
    private void AccountHasNoPassword(params string[] providers)
    {
        _identity.HasPasswordAsync(_userId, Arg.Any<CancellationToken>()).Returns(false);
        _identity.GetUserEmailAsync(_userId, Arg.Any<CancellationToken>()).Returns(AccountEmail);
        _identity.GetLoginProvidersAsync(_userId, Arg.Any<CancellationToken>()).Returns(providers);
        _identity.GenerateChangeEmailTokenForPasswordlessAsync(_userId, Arg.Any<string>(), Arg.Any<CancellationToken>())
                 .Returns((true, "the-token", Array.Empty<string>(), false));
    }

    [Fact]
    public async Task Handle_ValidRequest_SendsConfirmationToNewEmail()
    {
        _identity.GenerateChangeEmailTokenAsync(_userId, "Password1!", "new@test.com", Arg.Any<CancellationToken>())
                 .Returns((true, "the-token", Array.Empty<string>(), false));

        await CreateSut().Handle(new RequestChangeEmailCommand(_userId, "Password1!", "new@test.com"), default);

        await _notifications.Received(1).SendEmailAsync(
            "new@test.com", Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnAccountWithAPassword_IsConfirmedByItsPassword_AndNeverByTheOtherWay()
    {
        _identity.GenerateChangeEmailTokenAsync(_userId, "Password1!", "new@test.com", Arg.Any<CancellationToken>())
                 .Returns((true, "the-token", Array.Empty<string>(), false));
        RequestChangeEmailCommand command = new(_userId, "Password1!", "new@test.com");

        await CreateSut().Handle(command, default);

        command.Method.Should().Be("password");
        command.AuditAction.Should().Be("account.email_change_requested");
        command.AuditTargetId.Should().Be(_userId);
        AuditMetadataBuilder.Build(command).Should().Be("{\"method\":\"password\"}");
        await _verifier.DidNotReceiveWithAnyArgs().VerifyPasswordlessAsync(default, default!, default!, default!, default);
        await _identity.DidNotReceiveWithAnyArgs().GenerateChangeEmailTokenForPasswordlessAsync(default, default!, default);
    }

    [Theory]
    [InlineData("google-id-token", null)]
    [InlineData(null, "link-token")]
    public async Task AnAccountWithAPassword_CannotConfirmWithGoogleOrALink(string? googleIdToken, string? confirmationToken)
    {
        Func<Task> act = () => CreateSut().Handle(
            new RequestChangeEmailCommand(_userId, null, "new@test.com", googleIdToken, confirmationToken), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(AccountProofVerifier.PasswordRequiredMessage);
        await _verifier.DidNotReceiveWithAnyArgs().VerifyPasswordlessAsync(default, default!, default!, default!, default);
        await _identity.DidNotReceiveWithAnyArgs().GenerateChangeEmailTokenAsync(default, default!, default!, default);
        await _identity.DidNotReceiveWithAnyArgs().GenerateChangeEmailTokenForPasswordlessAsync(default, default!, default);
        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, default);
    }

    // ── An account without a password (D51, AS6) ────────────────────────────────

    [Theory]
    [InlineData("google-id-token", null, "google")]
    [InlineData(null, "link-token", "email-link")]
    public async Task APasswordlessAccount_OnceItsProofHolds_GetsTheConfirmationMailAtTheNewAddress(
        string? googleIdToken, string? confirmationToken, string method)
    {
        AccountHasNoPassword("google");
        RequestChangeEmailCommand command = new(_userId, null, "new@test.com", googleIdToken, confirmationToken);

        await CreateSut().Handle(command, default);

        Received.InOrder(() =>
        {
            _verifier.VerifyPasswordlessAsync(
                _userId, AccountEmail, "change-email",
                Arg.Is<AccountProof>(p => p.Password == null && p.GoogleIdToken == googleIdToken && p.ConfirmationToken == confirmationToken),
                Arg.Any<CancellationToken>());
            _identity.GenerateChangeEmailTokenForPasswordlessAsync(_userId, "new@test.com", Arg.Any<CancellationToken>());
        });
        await _notifications.Received(1).SendEmailAsync("new@test.com", Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _notifications.DidNotReceive().SendEmailAsync(AccountEmail, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _identity.DidNotReceiveWithAnyArgs().GenerateChangeEmailTokenAsync(default, default!, default!, default);
        command.Method.Should().Be(method);
        AuditMetadataBuilder.Build(command).Should().Be($"{{\"method\":\"{method}\"}}");
    }

    [Fact]
    public async Task APasswordlessAccount_WhoseProofIsRefused_GetsNoTokenAndNoMail()
    {
        AccountHasNoPassword("google");
        _verifier.VerifyPasswordlessAsync(default, default!, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new BusinessRuleViolationException(AccountProofVerifier.FailureMessage));

        Func<Task> act = () => CreateSut().Handle(new RequestChangeEmailCommand(_userId, null, "new@test.com", "stale-token"), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(AccountProofVerifier.FailureMessage);
        await _identity.DidNotReceiveWithAnyArgs().GenerateChangeEmailTokenForPasswordlessAsync(default, default!, default);
        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task APasswordlessAccount_ThatSendsAPassword_IsLeftToTheVerifier_NeverToThePasswordCheck()
    {
        AccountHasNoPassword("google");
        _verifier.VerifyPasswordlessAsync(default, default!, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new BusinessRuleViolationException(AccountProofVerifier.FailureMessage));

        Func<Task> act = () => CreateSut().Handle(new RequestChangeEmailCommand(_userId, "anything", "new@test.com"), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(AccountProofVerifier.FailureMessage);
        await _identity.DidNotReceiveWithAnyArgs().GenerateChangeEmailTokenAsync(default, default!, default!, default);
    }

    [Theory]
    [InlineData("gia@test.com")]
    [InlineData("GIA@Test.com")]
    public async Task APasswordlessAccount_AskingForItsOwnAddress_IsRefused_BeforeItsProofIsUsedUp(string newEmail)
    {
        AccountHasNoPassword("google");

        Func<Task> act = () => CreateSut().Handle(new RequestChangeEmailCommand(_userId, null, newEmail, null, "link-token"), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(RequestChangeEmailHandler.SameEmailMessage);
        await _verifier.DidNotReceiveWithAnyArgs().VerifyPasswordlessAsync(default, default!, default!, default!, default);
    }

    [Fact]
    public async Task APasswordlessAccount_WithNoStoredLogin_CannotChangeItsEmailByLink_SoItIsNeverLeftWithoutAWayIn()
    {
        AccountHasNoPassword(); // created before D51 and not signed in with Google since

        Func<Task> act = () => CreateSut().Handle(new RequestChangeEmailCommand(_userId, null, "new@test.com", null, "link-token"), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(RequestChangeEmailHandler.NoSignInMethodMessage);
        await _verifier.DidNotReceiveWithAnyArgs().VerifyPasswordlessAsync(default, default!, default!, default!, default);
        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task APasswordlessAccount_WithNoStoredLogin_ConfirmsWithGoogle_WhichStoresTheLogin()
    {
        AccountHasNoPassword();

        await CreateSut().Handle(new RequestChangeEmailCommand(_userId, null, "new@test.com", "google-id-token"), default);

        await _verifier.Received(1).VerifyPasswordlessAsync(
            _userId, AccountEmail, "change-email", Arg.Any<AccountProof>(), Arg.Any<CancellationToken>());
        await _notifications.Received(1).SendEmailAsync("new@test.com", Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APasswordlessAccount_LearnsThatTheAddressIsTaken_OnlyAfterItsProofHeld()
    {
        AccountHasNoPassword("apple");
        _identity.GenerateChangeEmailTokenForPasswordlessAsync(_userId, "taken@test.com", Arg.Any<CancellationToken>())
                 .Returns((false, (string?)null, new[] { "That email is already in use." }, true));

        Func<Task> act = () => CreateSut().Handle(new RequestChangeEmailCommand(_userId, null, "taken@test.com", null, "link-token"), default);

        await act.Should().ThrowAsync<ConflictException>();
        await _verifier.Received(1).VerifyPasswordlessAsync(
            _userId, AccountEmail, "change-email", Arg.Any<AccountProof>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AMissingAccount_Is404()
    {
        _identity.HasPasswordAsync(_userId, Arg.Any<CancellationToken>()).Returns(false);
        _identity.GetUserEmailAsync(_userId, Arg.Any<CancellationToken>()).Returns((string?)null);

        Func<Task> act = () => CreateSut().Handle(new RequestChangeEmailCommand(_userId, null, "new@test.com", "google-id-token"), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ── Validator: exactly one confirmation ─────────────────────────────────────

    [Theory]
    [InlineData("pw", null, null)]
    [InlineData(null, "google-id-token", null)]
    [InlineData(null, null, "link-token")]
    public void Validator_AcceptsExactlyOneConfirmation(string? password, string? googleIdToken, string? confirmationToken) =>
        new RequestChangeEmailValidator().ShouldBeValid(
            new RequestChangeEmailCommand(_userId, password, "new@test.com", googleIdToken, confirmationToken));

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", "", "")]
    [InlineData("pw", "google-id-token", null)]
    [InlineData("pw", null, "link-token")]
    [InlineData(null, "google-id-token", "link-token")]
    [InlineData("pw", "google-id-token", "link-token")]
    public void Validator_RefusesNoneOrSeveral(string? password, string? googleIdToken, string? confirmationToken)
    {
        FluentValidation.Results.ValidationResult result = new RequestChangeEmailValidator().ShouldFailOn(
            new RequestChangeEmailCommand(_userId, password, "new@test.com", googleIdToken, confirmationToken), "CurrentPassword");

        result.Errors.Should().Contain(e => e.ErrorMessage == AccountProof.ExactlyOneMessage);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public void Validator_StillRequiresAValidNewEmail(string newEmail) =>
        new RequestChangeEmailValidator().ShouldFailOn(new RequestChangeEmailCommand(_userId, "pw", newEmail), "NewEmail");

    [Fact]
    public void Validator_RefusesOverlongValues()
    {
        RequestChangeEmailValidator validator = new();

        validator.ShouldFailOn(new RequestChangeEmailCommand(_userId, new string('p', 201), "new@test.com"), "CurrentPassword");
        validator.ShouldFailOn(new RequestChangeEmailCommand(_userId, null, "new@test.com", new string('g', 4097)), "GoogleIdToken");
        validator.ShouldFailOn(new RequestChangeEmailCommand(_userId, null, "new@test.com", null, new string('c', 513)), "ConfirmationToken");
    }

    [Fact]
    public async Task Handle_WrongPassword_ThrowsBusinessRuleViolationException()
    {
        _identity.CheckPasswordAsync(_userId, "Wrong!", Arg.Any<CancellationToken>()).Returns(false);

        Func<Task> act = () => CreateSut().Handle(
            new RequestChangeEmailCommand(_userId, "Wrong!", "new@test.com"), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>()
            .WithMessage("Incorrect password.");
        // D53 (A4): checked through the lockout, before any token is issued.
        await _verifier.Received(1).ConfirmWithPasswordAsync(
            _userId, Arg.Any<Func<CancellationToken, Task<bool>>>(), "Incorrect password.", Arg.Any<CancellationToken>());
        await _identity.DidNotReceiveWithAnyArgs().GenerateChangeEmailTokenAsync(default, default!, default!, default);
        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task Handle_PasswordAccount_LockedOut_Gets429_AndSendsNothing()
    {
        _verifier.ConfirmWithPasswordAsync(default, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new TooManyAttemptsException(AccountProofVerifier.LockedOutMessage, TimeSpan.FromMinutes(15)));

        Func<Task> act = () => CreateSut().Handle(new RequestChangeEmailCommand(_userId, "Password1!", "new@test.com"), default);

        await act.Should().ThrowAsync<TooManyAttemptsException>();
        await _identity.DidNotReceiveWithAnyArgs().GenerateChangeEmailTokenAsync(default, default!, default!, default);
        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task Handle_EmailAlreadyTaken_ThrowsConflictException()
    {
        _identity.GenerateChangeEmailTokenAsync(_userId, "Password1!", "taken@test.com", Arg.Any<CancellationToken>())
                 .Returns((false, (string?)null, new[] { "That email is already in use." }, true));

        Func<Task> act = () => CreateSut().Handle(
            new RequestChangeEmailCommand(_userId, "Password1!", "taken@test.com"), default);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Handle_EmailSendFails_ThrowsServiceUnavailableException()
    {
        _identity.GenerateChangeEmailTokenAsync(_userId, "Password1!", "new@test.com", Arg.Any<CancellationToken>())
                 .Returns((true, "the-token", Array.Empty<string>(), false));
        _notifications.SendEmailAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                      .ThrowsAsync(new Exception("SMTP down"));

        Func<Task> act = () => CreateSut().Handle(
            new RequestChangeEmailCommand(_userId, "Password1!", "new@test.com"), default);

        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }

    [Fact]
    public async Task Handle_ValidRequest_BuildsConfirmUrlWithTokenAndNewEmail()
    {
        _identity.GenerateChangeEmailTokenAsync(_userId, "Password1!", "new@test.com", Arg.Any<CancellationToken>())
                 .Returns((true, "abc123", Array.Empty<string>(), false));

        await CreateSut().Handle(new RequestChangeEmailCommand(_userId, "Password1!", "new@test.com"), default);

        _emailRenderer.Received(1).RenderChangeEmailConfirmation(
            Arg.Is<string>(url =>
                url.Contains("confirm-change-email") &&
                url.Contains("token=abc123") &&
                url.Contains($"userId={_userId}") &&
                url.Contains("newEmail=new%40test.com")));
    }
}
