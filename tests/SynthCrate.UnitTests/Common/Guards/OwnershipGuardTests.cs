using FluentAssertions;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Common.Guards;

/// <summary>
/// OwnershipGuard's three rules (P2.4): 404 for a missing row and for someone else's row alike, the admin passes, and
/// nothing depends on a query filter (FakeDbContext has none, so these tests prove the explicit comparison carries it).
/// </summary>
public class OwnershipGuardTests
{
    private sealed record Owned(Guid? OwnerUserId);

    private readonly FakeDbContext _db = FakeDbContext.Create();

    private Artist AddArtist(Guid? userId)
    {
        Artist artist = new() { UserId = userId, FirstName = "Rui", LastName = "Tavares", Email = $"{Guid.NewGuid():N}@test.local" };
        _db.Artists.Add(artist);
        _db.SaveChanges();
        return artist;
    }

    [Fact]
    public void EnsureOwned_Owner_ReturnsTheRow()
    {
        Guid userId = Guid.NewGuid();
        Owned row = new(userId);

        OwnershipGuard.EnsureOwned(row, r => r.OwnerUserId, new FakeCurrentUser(userId, "listener"), "Owned", 1)
            .Should().BeSameAs(row);
    }

    [Fact]
    public void EnsureOwned_SomeoneElsesRow_ThrowsNotFound()
    {
        Owned row = new(Guid.NewGuid());

        Action act = () => OwnershipGuard.EnsureOwned(row, r => r.OwnerUserId, FakeCurrentUser.Artist(), "Owned", 1);

        act.Should().Throw<NotFoundException>();
    }

    [Fact]
    public void EnsureOwned_MissingRow_ThrowsTheSameNotFound()
    {
        Action act = () => OwnershipGuard.EnsureOwned<Owned>(null, r => r.OwnerUserId, FakeCurrentUser.Artist(), "Owned", 1);

        act.Should().Throw<NotFoundException>().WithMessage("Owned '1' was not found.");
    }

    [Fact]
    public void EnsureOwned_SomeoneElsesRow_HasTheSameMessageAsAMissingOne()
    {
        // Ids can't be probed: the two refusals are indistinguishable.
        Owned row = new(Guid.NewGuid());

        Action act = () => OwnershipGuard.EnsureOwned(row, r => r.OwnerUserId, FakeCurrentUser.Artist(), "Owned", 1);

        act.Should().Throw<NotFoundException>().WithMessage("Owned '1' was not found.");
    }

    [Fact]
    public void EnsureOwned_Admin_PassesOnAnyRow()
    {
        Owned row = new(Guid.NewGuid());

        OwnershipGuard.EnsureOwned(row, r => r.OwnerUserId, FakeCurrentUser.Admin(), "Owned", 1).Should().BeSameAs(row);
    }

    [Fact]
    public void EnsureOwned_AdminRoleIsCaseInsensitive()
    {
        Owned row = new(Guid.NewGuid());

        OwnershipGuard.EnsureOwned(row, r => r.OwnerUserId, new FakeCurrentUser(Guid.NewGuid(), "Admin"), "Owned", 1)
            .Should().BeSameAs(row);
    }

    [Theory]
    [InlineData("label_manager")]
    [InlineData("creator")]
    [InlineData("listener")]
    public void EnsureOwned_NoNonAdminRoleBypassesOwnership(string role)
    {
        Owned row = new(Guid.NewGuid());

        Action act = () => OwnershipGuard.EnsureOwned(row, r => r.OwnerUserId, new FakeCurrentUser(Guid.NewGuid(), role), "Owned", 1);

        act.Should().Throw<NotFoundException>();
    }

    [Fact]
    public void EnsureOwned_RowWithNoOwner_NeverMatches_EvenACallerWithAnEmptyId()
    {
        // An unclaimed row (owner null) or a caller with no id must never be treated as a match.
        Action nullOwner = () => OwnershipGuard.EnsureOwned(new Owned(null), r => r.OwnerUserId,
            new FakeCurrentUser(Guid.Empty, "creator"), "Owned", 1);
        Action emptyOwner = () => OwnershipGuard.EnsureOwned(new Owned(Guid.Empty), r => r.OwnerUserId,
            new FakeCurrentUser(Guid.Empty, "creator"), "Owned", 1);

        nullOwner.Should().Throw<NotFoundException>();
        emptyOwner.Should().Throw<NotFoundException>();
    }

    [Fact]
    public async Task LoadOwnedArtistAsync_OwnArtist_ReturnsIt()
    {
        Guid userId = Guid.NewGuid();
        Artist own = AddArtist(userId);

        Artist loaded = await OwnershipGuard.LoadOwnedArtistAsync(_db.Artists, own.Id, new FakeCurrentUser(userId, "creator"), default);

        loaded.Id.Should().Be(own.Id);
    }

    [Fact]
    public async Task LoadOwnedArtistAsync_AnotherCreatorsArtist_ThrowsNotFound()
    {
        Artist other = AddArtist(Guid.NewGuid());

        Func<Task> act = () => OwnershipGuard.LoadOwnedArtistAsync(_db.Artists, other.Id, FakeCurrentUser.Artist(), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task LoadOwnedArtistAsync_UnclaimedArtist_ThrowsNotFound()
    {
        Artist unclaimed = AddArtist(userId: null);

        Func<Task> act = () => OwnershipGuard.LoadOwnedArtistAsync(_db.Artists, unclaimed.Id, FakeCurrentUser.Artist(), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task LoadOwnedArtistAsync_UnknownId_ThrowsNotFound()
    {
        Func<Task> act = () => OwnershipGuard.LoadOwnedArtistAsync(_db.Artists, Guid.NewGuid(), FakeCurrentUser.Admin(), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task EnsureOwnsArtistAsync_Admin_PassesOnAnyArtist()
    {
        Artist any = AddArtist(Guid.NewGuid());

        Func<Task> act = () => OwnershipGuard.EnsureOwnsArtistAsync(_db, any.Id, FakeCurrentUser.Admin(), default);

        await act.Should().NotThrowAsync();
    }
}
