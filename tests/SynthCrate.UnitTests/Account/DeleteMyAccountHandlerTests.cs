using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Account;

public class DeleteMyAccountHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Artist();

    public DeleteMyAccountHandlerTests()
    {
        _identity.GetUserEmailAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns("me@test.local");
        _identity.LoginAsync("me@test.local", "right").Returns((true, "jwt", (string?)null));
        _identity.LoginAsync("me@test.local", "wrong").Returns((false, (string?)null, "Invalid credentials."));
    }

    private DeleteMyAccountHandler CreateSut() => new(_db, _user, _identity, TimeProvider.System);

    [Fact]
    public async Task WrongPassword_DeletesNothing()
    {
        Artist artist = new() { UserId = _user.UserId, FirstName = "Ana", LastName = "Kola", Email = "me@test.local" };
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().Handle(new DeleteMyAccountCommand(new DeleteMyAccountRequest("wrong")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(DeleteMyAccountHandler.WrongPasswordMessage);
        await _identity.DidNotReceiveWithAnyArgs().DeleteUserAsync(default, default);
        _db.Artists.Single().UserId.Should().Be(_user.UserId);
    }

    [Fact]
    public async Task Success_DetachesTheProfile_DeletesPrivateRows_AnonymisesKeptRows_AndDeletesTheUser()
    {
        Artist artist = new() { UserId = _user.UserId, FirstName = "Ana", LastName = "Kola", Email = "me@test.local" };
        _db.Artists.Add(artist);
        _db.SavedPortfolioImages.Add(new SavedPortfolioImage { UserId = _user.UserId, PortfolioImageId = Guid.NewGuid() });
        Review review = Review.ForArtist(Guid.NewGuid(), _user.UserId, "Ana Kola", 5, "Great");
        _db.Reviews.Add(review);
        await _db.SaveChangesAsync();
        DeleteMyAccountCommand command = new(new DeleteMyAccountRequest("right"));

        await CreateSut().Handle(command, default);

        Artist kept = _db.Artists.Single();
        kept.UserId.Should().BeNull();
        kept.AccountDeletedAt.Should().NotBeNull();
        kept.Email.Should().BeEmpty();
        kept.FirstName.Should().Be("Ana");
        _db.SavedPortfolioImages.Should().BeEmpty();
        Review keptReview = _db.Reviews.Single();
        keptReview.AuthorUserId.Should().Be(_user.UserId);
        keptReview.AuthorName.Should().Be(Review.DeletedAuthorName);
        await _identity.Received(1).DeleteUserAsync(_user.UserId, Arg.Any<CancellationToken>());
        command.AuditTargetId.Should().Be(_user.UserId);
        command.AuditAction.Should().Be("account.deleted");
    }

    [Fact]
    public void Validator_RequiresAPassword() =>
        new DeleteMyAccountValidator().ShouldFailOn(new DeleteMyAccountCommand(new DeleteMyAccountRequest("")), "Request.Password");
}
