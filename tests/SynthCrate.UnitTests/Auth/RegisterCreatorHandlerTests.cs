using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Application.Auth.Validators;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

public class RegisterCreatorHandlerTests
{
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly INotificationService _notifications = Substitute.For<INotificationService>();
    private readonly IAppSettings _appSettings = Substitute.For<IAppSettings>();
    private readonly Guid _userId = Guid.NewGuid();

    public RegisterCreatorHandlerTests()
    {
        _appSettings.BaseUrl.Returns("https://synthcrate.test");
        _identity.GenerateEmailConfirmationTokenAsync(Arg.Any<Guid>()).Returns("token");
        _identity.CreateUserAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>())
            .Returns((true, _userId, Array.Empty<string>()));
    }

    private RegisterCreatorHandler CreateSut(FakeDbContext? db = null) => new(
        _identity, db ?? _db, Substitute.For<IEmailRenderer>(), _notifications, _appSettings,
        NullLogger<RegisterCreatorHandler>.Instance);

    private static RegisterCreatorCommand Command(string first = "Ana", string last = "Kola") =>
        new(new RegisterCreatorRequest("ana@example.com", "Password1!", first, last));

    [Fact]
    public async Task Handle_CreatesACreatorAccount_AndItsProfileLinkedByUserId()
    {
        await CreateSut().Handle(Command(), default);

        await _identity.Received(1).CreateUserAsync("ana@example.com", "Password1!", "creator", "Ana");
        Artist artist = _db.Artists.Single();
        artist.UserId.Should().Be(_userId);
        artist.FirstName.Should().Be("Ana");
        artist.LastName.Should().Be("Kola");
        artist.Email.Should().Be("ana@example.com");
        artist.Slug.Should().Be("ana-kola");
    }

    [Fact]
    public async Task Handle_SlugAlreadyTaken_GetsANumberedSlug()
    {
        Artist existing = new() { FirstName = "Ana", LastName = "Kola", Email = "other@example.com" };
        existing.SetSlug("ana-kola");
        _db.Artists.Add(existing);
        await _db.SaveChangesAsync();

        await CreateSut().Handle(Command(), default);

        _db.Artists.Single(a => a.UserId == _userId).Slug.Should().Be("ana-kola-2");
    }

    [Fact]
    public async Task Handle_TrimsTheName()
    {
        await CreateSut().Handle(Command("  Ana ", " Kola  "), default);

        Artist artist = _db.Artists.Single();
        artist.FirstName.Should().Be("Ana");
        artist.LastName.Should().Be("Kola");
    }

    [Fact]
    public async Task Handle_IdentityFailure_ThrowsAndCreatesNoProfile()
    {
        _identity.CreateUserAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>())
            .Returns((false, Guid.Empty, new[] { "Email already taken." }));

        Func<Task> act = () => CreateSut().Handle(Command(), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("*Email already taken*");
        _db.Artists.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_ProfileCannotBeSaved_DeletesTheNewAccount()
    {
        FakeDbContext broken = FakeDbContext.Create();
        await broken.DisposeAsync();

        Func<Task> act = () => CreateSut(broken).Handle(Command(), default);

        await act.Should().ThrowAsync<ObjectDisposedException>();
        await _identity.Received(1).DeleteUserAsync(_userId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_SlugOfASoftDeletedProfile_StaysReserved()
    {
        Artist deleted = new() { FirstName = "Ana", LastName = "Kola", Email = "old@example.com", DeletedAt = DateTime.UtcNow };
        deleted.SetSlug("ana-kola");
        _db.Artists.Add(deleted);
        await _db.SaveChangesAsync();

        await CreateSut().Handle(Command(), default);

        _db.Artists.Single(a => a.UserId == _userId).Slug.Should().Be("ana-kola-2");
    }

    [Fact]
    public async Task Handle_UniqueIndexRejectsTheSlug_ThrowsTheSlugTakenError_AndDeletesTheNewAccount()
    {
        // A concurrent sign-up took the slug after the loop picked it: the unique index rejects the save.
        ThrowOnSaveInterceptor interceptor = new(ThrowOnSaveInterceptor.DuplicateKey("ana-kola", "artists.ix_artists_slug"))
        {
            Armed = true,
        };
        FakeDbContext db = ThrowOnSaveInterceptor.CreateContext(interceptor);

        Func<Task> act = () => CreateSut(db).Handle(Command(), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("The slug 'ana-kola' is already in use.");
        await _identity.Received(1).DeleteUserAsync(_userId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_VerificationEmailFails_SignUpStillSucceeds()
    {
        _notifications.SendEmailAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("smtp down")));

        Func<Task> act = () => CreateSut().Handle(Command(), default);

        await act.Should().NotThrowAsync();
        _db.Artists.Should().ContainSingle();
    }
}

public class RegisterCreatorValidatorTests
{
    private readonly RegisterCreatorValidator _sut = new();

    private static RegisterCreatorCommand Command(string email = "ana@example.com", string password = "Password1!",
        string first = "Ana", string last = "Kola") =>
        new(new RegisterCreatorRequest(email, password, first, last));

    [Fact]
    public void Validate_ValidCommand_IsValid() => _sut.ShouldBeValid(Command());

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public void Validate_BadEmail_FailsOnEmail(string email) => _sut.ShouldFailOn(Command(email: email), "Request.Email");

    [Fact]
    public void Validate_ShortPassword_FailsOnPassword() => _sut.ShouldFailOn(Command(password: "Pass1!"), "Request.Password");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_BlankFirstName_FailsOnFirstName(string first) => _sut.ShouldFailOn(Command(first: first), "Request.FirstName");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_BlankLastName_FailsOnLastName(string last) => _sut.ShouldFailOn(Command(last: last), "Request.LastName");
}
