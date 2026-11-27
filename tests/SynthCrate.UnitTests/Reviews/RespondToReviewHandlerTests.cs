using FluentAssertions;
using SynthCrate.Application.Reviews.Commands;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Reviews;

/// <summary>
/// The reviewed creator (or an admin) answers a review of their profile or one of their portfolio images; anyone
/// else gets 404 (OwnershipGuard). The template let the studio owner answer any review in their studio, including
/// studio reviews; studios went with tenancy (P2).
/// </summary>
public class RespondToReviewHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly Guid _creatorUserId = Guid.NewGuid();

    private RespondToReviewHandler CreateSut(ICurrentUser user) => new(_db, user);

    private FakeCurrentUser Creator => new(_creatorUserId, "creator");

    private async Task<Artist> SeedArtist(Guid? userId)
    {
        Artist artist = new() { UserId = userId, FirstName = "Maria", LastName = "Silva", Email = $"{Guid.NewGuid():N}@example.com" };
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();
        return artist;
    }

    private async Task<Review> SeedArtistReview(Guid artistId)
    {
        Review review = Review.ForArtist(artistId, Guid.NewGuid(), "Ana Silva", 5, "Amazing work!");
        _db.Reviews.Add(review);
        await _db.SaveChangesAsync();
        return review;
    }

    [Fact]
    public async Task Responds_successfully_when_review_is_for_the_callers_own_artist_profile()
    {
        Artist own = await SeedArtist(_creatorUserId);
        Review review = await SeedArtistReview(own.Id);

        await CreateSut(Creator).Handle(new RespondToReviewCommand(review.Id, "Thanks Ana!"), CancellationToken.None);

        Review? persisted = await _db.Reviews.FindAsync(review.Id);
        persisted!.OwnerResponse.Should().Be("Thanks Ana!");
        persisted.OwnerResponseAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Responds_successfully_when_review_is_for_one_of_the_callers_portfolio_images()
    {
        Artist own = await SeedArtist(_creatorUserId);
        PortfolioImage image = new() { ArtistId = own.Id, ImageUrl = "https://img/1.jpg" };
        _db.PortfolioImages.Add(image);
        await _db.SaveChangesAsync();
        Review review = Review.ForPortfolioImage(image.Id, Guid.NewGuid(), "Ana Silva", 5, "Lovely piece.");
        _db.Reviews.Add(review);
        await _db.SaveChangesAsync();

        await CreateSut(Creator).Handle(new RespondToReviewCommand(review.Id, "Thank you!"), CancellationToken.None);

        (await _db.Reviews.FindAsync(review.Id))!.OwnerResponse.Should().Be("Thank you!");
    }

    [Fact]
    public async Task Admin_can_respond_to_any_review()
    {
        Artist someone = await SeedArtist(Guid.NewGuid());
        Review review = await SeedArtistReview(someone.Id);

        await CreateSut(FakeCurrentUser.Admin()).Handle(new RespondToReviewCommand(review.Id, "Noted."), CancellationToken.None);

        (await _db.Reviews.FindAsync(review.Id))!.OwnerResponse.Should().Be("Noted.");
    }

    [Fact]
    public async Task Throws_NotFoundException_when_review_does_not_exist()
    {
        Func<Task> act = () => CreateSut(Creator)
            .Handle(new RespondToReviewCommand(Guid.NewGuid(), "Thanks!"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Throws_NotFoundException_when_review_is_about_another_creator()
    {
        Artist other = await SeedArtist(Guid.NewGuid());
        Review review = await SeedArtistReview(other.Id);

        Func<Task> act = () => CreateSut(Creator)
            .Handle(new RespondToReviewCommand(review.Id, "Thanks!"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        (await _db.Reviews.FindAsync(review.Id))!.OwnerResponse.Should().BeNull();
    }

    [Fact]
    public async Task Throws_NotFoundException_for_a_label_manager_who_does_not_own_the_artist()
    {
        Artist other = await SeedArtist(Guid.NewGuid());
        Review review = await SeedArtistReview(other.Id);

        Func<Task> act = () => CreateSut(FakeCurrentUser.Owner())
            .Handle(new RespondToReviewCommand(review.Id, "Thanks!"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Respond_is_idempotent_calling_twice_updates_owner_response_at()
    {
        Artist own = await SeedArtist(_creatorUserId);
        Review review = await SeedArtistReview(own.Id);

        await CreateSut(Creator).Handle(new RespondToReviewCommand(review.Id, "First reply"), CancellationToken.None);
        (await _db.Reviews.FindAsync(review.Id))!.OwnerResponse.Should().Be("First reply");

        await CreateSut(Creator).Handle(new RespondToReviewCommand(review.Id, "Updated reply"), CancellationToken.None);
        Review? afterSecond = await _db.Reviews.FindAsync(review.Id);

        afterSecond!.OwnerResponse.Should().Be("Updated reply");
        afterSecond.OwnerResponseAt.Should().NotBeNull();
    }
}
