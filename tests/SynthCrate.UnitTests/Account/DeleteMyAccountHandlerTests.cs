using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SynthCrate.Application.Account;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Application.Common;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Account;

public class DeleteMyAccountHandlerTests
{
    private const string Email = "me@test.local";

    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IAccountProofVerifier _verifier = Substitute.For<IAccountProofVerifier>();
    private readonly IUserSessionService _sessions = Substitute.For<IUserSessionService>();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Artist();

    public DeleteMyAccountHandlerTests()
    {
        _identity.GetUserEmailAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(Email);
        _identity.HasPasswordAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(true);
        _identity.LoginAsync(Email, "right").Returns((true, _user.UserId, (string?)null));
        _identity.LoginAsync(Email, "wrong").Returns((false, Guid.Empty, "Invalid credentials."));
        // The substitute verifier runs the password check it is given, as the real one does when not locked out (D53, A4).
        _verifier.ConfirmWithPasswordAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(async call =>
            {
                if (!await call.ArgAt<Func<CancellationToken, Task<bool>>>(1)(default))
                    throw new BusinessRuleViolationException(call.ArgAt<string>(2));
            });
    }

    private DeleteMyAccountHandler CreateSut() => new(_db, _user, _identity, _verifier, _sessions, TimeProvider.System);

    private void AccountHasNoPassword() =>
        _identity.HasPasswordAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(false);

    private async Task<Artist> SeedProfileAsync()
    {
        Artist artist = new() { UserId = _user.UserId, FirstName = "Ana", LastName = "Kola", Email = Email };
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();
        return artist;
    }

    private async Task ShouldHaveDeletedNothingAsync()
    {
        await _identity.DidNotReceiveWithAnyArgs().DeleteUserAsync(default, default);
        _db.Artists.Single().UserId.Should().Be(_user.UserId);
    }

    // ── An account with a password: as before ───────────────────────────────────

    [Fact]
    public async Task WrongPassword_DeletesNothing()
    {
        await SeedProfileAsync();

        Func<Task> act = () => CreateSut().Handle(new DeleteMyAccountCommand(new DeleteMyAccountRequest("wrong")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(DeleteMyAccountHandler.WrongPasswordMessage);
        await ShouldHaveDeletedNothingAsync();
        // D53 (A4): through the lockout, with this action's own sentence.
        await _verifier.Received(1).ConfirmWithPasswordAsync(
            _user.UserId, Arg.Any<Func<CancellationToken, Task<bool>>>(), DeleteMyAccountHandler.WrongPasswordMessage, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task APasswordAccount_LockedOut_Gets429_AndDeletesNothing()
    {
        await SeedProfileAsync();
        _verifier.ConfirmWithPasswordAsync(default, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new TooManyAttemptsException(AccountProofVerifier.LockedOutMessage, TimeSpan.FromMinutes(15)));

        Func<Task> act = () => CreateSut().Handle(new DeleteMyAccountCommand(new DeleteMyAccountRequest("right")), default);

        await act.Should().ThrowAsync<TooManyAttemptsException>();
        await ShouldHaveDeletedNothingAsync();
    }

    [Fact]
    public async Task Success_DetachesTheProfile_AndDeletesTheUser()
    {
        await SeedProfileAsync();
        DeleteMyAccountCommand command = new(new DeleteMyAccountRequest("right"));

        await CreateSut().Handle(command, default);

        Artist kept = _db.Artists.Single();
        kept.UserId.Should().BeNull();
        kept.AccountDeletedAt.Should().NotBeNull();
        kept.Email.Should().BeEmpty();
        kept.FirstName.Should().Be("Ana");
        await _identity.Received(1).DeleteUserAsync(_user.UserId, Arg.Any<CancellationToken>());
        command.AuditTargetId.Should().Be(_user.UserId);
        command.AuditAction.Should().Be("account.deleted");
        command.Method.Should().Be("password");
        await _verifier.DidNotReceiveWithAnyArgs().VerifyPasswordlessAsync(default, default!, default!, default!, default);
    }

    [Theory]
    [InlineData("google-id-token", null)]
    [InlineData(null, "link-token")]
    public async Task AnAccountWithAPassword_CannotConfirmWithGoogleOrALink(string? googleIdToken, string? confirmationToken)
    {
        await SeedProfileAsync();

        Func<Task> act = () => CreateSut().Handle(
            new DeleteMyAccountCommand(new DeleteMyAccountRequest(null, googleIdToken, confirmationToken)), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(AccountProofVerifier.PasswordRequiredMessage);
        await _verifier.DidNotReceiveWithAnyArgs().VerifyPasswordlessAsync(default, default!, default!, default!, default);
        await _identity.DidNotReceiveWithAnyArgs().LoginAsync(default!, default!);
        await ShouldHaveDeletedNothingAsync();
    }

    // ── An account without a password (D51, AS5) ────────────────────────────────

    [Theory]
    [InlineData("google-id-token", null, "google")]
    [InlineData(null, "link-token", "email-link")]
    public async Task APasswordlessAccount_DeletesOnceItsProofHolds_AndTheMethodIsRecorded(
        string? googleIdToken, string? confirmationToken, string method)
    {
        AccountHasNoPassword();
        await SeedProfileAsync();
        DeleteMyAccountCommand command = new(new DeleteMyAccountRequest(null, googleIdToken, confirmationToken));

        await CreateSut().Handle(command, default);

        await _verifier.Received(1).VerifyPasswordlessAsync(
            _user.UserId, Email, "delete-account",
            Arg.Is<AccountProof>(p => p.Password == null && p.GoogleIdToken == googleIdToken && p.ConfirmationToken == confirmationToken),
            Arg.Any<CancellationToken>());
        await _identity.Received(1).DeleteUserAsync(_user.UserId, Arg.Any<CancellationToken>());
        await _identity.DidNotReceiveWithAnyArgs().LoginAsync(default!, default!);
        Artist kept = _db.Artists.Single();
        (kept.UserId, kept.Email).Should().Be(((Guid?)null, string.Empty));
        command.Method.Should().Be(method);

        // AS9: the audit row keeps the method, never the proof.
        string metadata = AuditMetadataBuilder.Build(command);
        metadata.Should().Be($"{{\"method\":\"{method}\"}}");
    }

    [Fact]
    public async Task APasswordlessAccount_WhoseProofIsRefused_DeletesNothing()
    {
        AccountHasNoPassword();
        await SeedProfileAsync();
        _verifier.VerifyPasswordlessAsync(default, default!, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new BusinessRuleViolationException(AccountProofVerifier.FailureMessage));

        Func<Task> act = () => CreateSut().Handle(new DeleteMyAccountCommand(new DeleteMyAccountRequest(null, "stale-token")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("We couldn't confirm it's you. Try again.");
        await ShouldHaveDeletedNothingAsync();
    }

    [Fact]
    public async Task APasswordlessAccount_ThatSendsAPassword_IsLeftToTheVerifier_WhichRefusesIt()
    {
        AccountHasNoPassword();
        await SeedProfileAsync();
        _verifier.VerifyPasswordlessAsync(default, default!, default!, default!, default)
            .ThrowsAsyncForAnyArgs(new BusinessRuleViolationException(AccountProofVerifier.FailureMessage));

        Func<Task> act = () => CreateSut().Handle(new DeleteMyAccountCommand(new DeleteMyAccountRequest("anything")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(AccountProofVerifier.FailureMessage);
        await _verifier.Received(1).VerifyPasswordlessAsync(
            _user.UserId, Email, "delete-account", Arg.Is<AccountProof>(p => p.Password == "anything"), Arg.Any<CancellationToken>());
        await _identity.DidNotReceiveWithAnyArgs().LoginAsync(default!, default!);
        await ShouldHaveDeletedNothingAsync();
    }

    [Theory]
    [InlineData(typeof(TooManyAttemptsException))]
    [InlineData(typeof(NotFoundException))]
    public async Task ALockout_OrAnotherUsersLink_PassesThrough_AndDeletesNothing(Type exceptionType)
    {
        AccountHasNoPassword();
        await SeedProfileAsync();
        Exception thrown = exceptionType == typeof(TooManyAttemptsException)
            ? new TooManyAttemptsException(AccountProofVerifier.LockedOutMessage, TimeSpan.FromMinutes(15))
            : new NotFoundException("Confirmation link", "this account");
        _verifier.VerifyPasswordlessAsync(default, default!, default!, default!, default).ThrowsAsyncForAnyArgs(thrown);

        Func<Task> act = () => CreateSut().Handle(new DeleteMyAccountCommand(new DeleteMyAccountRequest(null, null, "their-link")), default);

        (await act.Should().ThrowAsync<Exception>()).Which.Should().BeOfType(exceptionType);
        await ShouldHaveDeletedNothingAsync();
    }

    // ── Validator: exactly one confirmation ─────────────────────────────────────

    [Theory]
    [InlineData("pw", null, null)]
    [InlineData(null, "google-id-token", null)]
    [InlineData(null, null, "link-token")]
    [InlineData("pw", "", "")]
    public void Validator_AcceptsExactlyOneConfirmation(string? password, string? googleIdToken, string? confirmationToken) =>
        new DeleteMyAccountValidator().ShouldBeValid(
            new DeleteMyAccountCommand(new DeleteMyAccountRequest(password, googleIdToken, confirmationToken)));

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", null, null)]
    [InlineData("", "", "")]
    [InlineData("pw", "google-id-token", null)]
    [InlineData("pw", null, "link-token")]
    [InlineData(null, "google-id-token", "link-token")]
    [InlineData("pw", "google-id-token", "link-token")]
    public void Validator_RefusesNoneOrSeveral(string? password, string? googleIdToken, string? confirmationToken)
    {
        FluentValidation.Results.ValidationResult result = new DeleteMyAccountValidator().ShouldFailOn(
            new DeleteMyAccountCommand(new DeleteMyAccountRequest(password, googleIdToken, confirmationToken)), "Request");

        result.Errors.Should().Contain(e => e.ErrorMessage == AccountProof.ExactlyOneMessage);
    }

    [Fact]
    public void Validator_RefusesOverlongValues()
    {
        DeleteMyAccountValidator validator = new();

        validator.ShouldFailOn(new DeleteMyAccountCommand(new DeleteMyAccountRequest(new string('p', 201))), "Request.Password");
        validator.ShouldFailOn(new DeleteMyAccountCommand(new DeleteMyAccountRequest(null, new string('g', 4097))), "Request.GoogleIdToken");
        validator.ShouldFailOn(new DeleteMyAccountCommand(new DeleteMyAccountRequest(null, null, new string('c', 513))), "Request.ConfirmationToken");
    }
}
