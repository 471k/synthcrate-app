using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Artists.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Artists;

public class UpdateArtistHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    // The admin may edit any profile; the template ran these as the studio owner, who no longer passes ownership (P2).
    private readonly FakeCurrentUser _currentUser = FakeCurrentUser.Admin();

    private UpdateArtistHandler CreateSut() => new(_db, _currentUser);

    private async Task<Artist> SeedArtist(string firstName, string lastName, string email, Guid? userId = null)
    {
        Artist artist = new()
        {
            UserId = userId,
            FirstName = firstName,
            LastName = lastName,
            Email = email,
        };
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();
        return artist;
    }

    [Fact]
    public async Task Handle_ExistingArtist_ReturnsUpdatedResponse()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        UpdateArtistRequest req = new("Ricardo", "Tavares", "ricardo@studio.com");

        ArtistResponse result = await CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        result.FirstName.Should().Be("Ricardo");
        result.LastName.Should().Be("Tavares");
        result.Email.Should().Be("ricardo@studio.com");
    }

    [Fact]
    public async Task Handle_ExistingArtist_PersistsChanges()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        UpdateArtistRequest req = new("Ricardo", "Ferreira", "ricardo@studio.com");

        await CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        Artist updated = _db.Artists.Single(a => a.Id == artist.Id);
        updated.FirstName.Should().Be("Ricardo");
        updated.LastName.Should().Be("Ferreira");
        updated.Email.Should().Be("ricardo@studio.com");
    }

    [Fact]
    public async Task Handle_SameEmail_DoesNotThrow()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        UpdateArtistRequest req = new("Rui", "Tavares", "rui@studio.com");

        Func<Task> act = () => CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_EmailTakenByOtherArtist_ThrowsBusinessRuleViolationException()
    {
        await SeedArtist("Ana", "Lima", "ana@studio.com");
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        UpdateArtistRequest req = new("Rui", "Tavares", "ana@studio.com");

        Func<Task> act = () => CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>()
            .WithMessage("*ana@studio.com*");
    }

    [Fact]
    public async Task Handle_ArtistNotFound_ThrowsNotFoundException()
    {
        UpdateArtistRequest req = new("X", "Y", "x@studio.com");

        Func<Task> act = () => CreateSut().Handle(new UpdateArtistCommand(Guid.NewGuid(), req), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_Update_SetsUpdatedAt()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        DateTime before = artist.UpdatedAt;

        await Task.Delay(10);
        UpdateArtistRequest req = new("Rui", "Tavares", "rui@studio.com");
        await CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        _db.Artists.Single(a => a.Id == artist.Id).UpdatedAt.Should().BeAfter(before);
    }

    [Fact]
    public async Task Handle_ArtistEditingOwnProfile_Succeeds()
    {
        FakeCurrentUser artistUser = FakeCurrentUser.Artist();
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com", userId: artistUser.UserId);
        UpdateArtistHandler sut = new(_db, artistUser);
        UpdateArtistRequest req = new("Rui", "Tavares", "rui@studio.com");

        Func<Task> act = () => sut.Handle(new UpdateArtistCommand(artist.Id, req), default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_ArtistEditingAnotherArtistsProfile_ThrowsNotFound()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com", userId: Guid.NewGuid());
        FakeCurrentUser otherArtistUser = FakeCurrentUser.Artist();
        UpdateArtistHandler sut = new(_db, otherArtistUser);
        UpdateArtistRequest req = new("Hacked", "Tavares", "rui@studio.com");

        Func<Task> act = () => sut.Handle(new UpdateArtistCommand(artist.Id, req), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ── Slug uniqueness (pre-run cleanup P2) ─────────────────────────────────────

    [Fact]
    public async Task Handle_SlugTakenByAnotherArtist_ThrowsTheSlugTakenError()
    {
        Artist other = await SeedArtist("Ana", "Lima", "ana@test.local");
        other.SetSlug("ana-lima");
        await _db.SaveChangesAsync();
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@test.local");

        Func<Task> act = () => CreateSut().Handle(
            new UpdateArtistCommand(artist.Id, new UpdateArtistRequest("Rui", "Tavares", "rui@test.local", "ana-lima")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("The slug 'ana-lima' is already in use.");
    }

    [Fact]
    public async Task Handle_SlugOfASoftDeletedArtist_StaysReserved()
    {
        Artist deleted = await SeedArtist("Ana", "Lima", "ana@test.local");
        deleted.SetSlug("ana-lima");
        deleted.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@test.local");

        Func<Task> act = () => CreateSut().Handle(
            new UpdateArtistCommand(artist.Id, new UpdateArtistRequest("Rui", "Tavares", "rui@test.local", "ana-lima")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("The slug 'ana-lima' is already in use.");
    }

    [Fact]
    public async Task Handle_LeavingASlugThatOnceRedirectedElsewhere_PointsTheRedirectAtItsLatestHolder()
    {
        Artist a = await SeedArtist("Ana", "Nova", "a@test.local");
        Artist b = await SeedArtist("Bea", "Nova", "b@test.local");
        a.SetSlug("nova");
        await _db.SaveChangesAsync();

        await CreateSut().Handle(new UpdateArtistCommand(a.Id, new UpdateArtistRequest("Ana", "Nova", "a@test.local", "nova-a")), default);
        await CreateSut().Handle(new UpdateArtistCommand(b.Id, new UpdateArtistRequest("Bea", "Nova", "b@test.local", "nova")), default);
        await CreateSut().Handle(new UpdateArtistCommand(b.Id, new UpdateArtistRequest("Bea", "Nova", "b@test.local", "nova-b")), default);

        SlugRedirect redirect = await _db.SlugRedirects.SingleAsync(r => r.TargetType == SeoTargetType.Creator && r.OldSlug == "nova");
        redirect.TargetId.Should().Be(b.Id);
    }

    [Fact]
    public async Task Handle_KeepingItsOwnSlug_Succeeds()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@test.local");
        artist.SetSlug("rui-tavares");
        await _db.SaveChangesAsync();

        ArtistResponse result = await CreateSut().Handle(
            new UpdateArtistCommand(artist.Id, new UpdateArtistRequest("Rui", "Tavares", "rui@test.local", "rui-tavares")), default);

        result.Slug.Should().Be("rui-tavares");
    }

    [Fact]
    public async Task Handle_UniqueIndexRejectsTheSlug_ThrowsTheSameErrorAsTheCheck()
    {
        // The race the code check can't see: another save took the slug after the check passed.
        ThrowOnSaveInterceptor interceptor = new(ThrowOnSaveInterceptor.DuplicateKey("ana-lima", "artists.ix_artists_slug"));
        FakeDbContext db = ThrowOnSaveInterceptor.CreateContext(interceptor);
        Artist artist = new() { FirstName = "Rui", LastName = "Tavares", Email = "rui@test.local" };
        db.Artists.Add(artist);
        await db.SaveChangesAsync();
        interceptor.Armed = true;

        Func<Task> act = () => new UpdateArtistHandler(db, _currentUser).Handle(
            new UpdateArtistCommand(artist.Id, new UpdateArtistRequest("Rui", "Tavares", "rui@test.local", "ana-lima")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("The slug 'ana-lima' is already in use.");
    }

    [Fact]
    public async Task Handle_DuplicateKeyOnAnotherIndex_IsNotReportedAsASlugConflict()
    {
        DbUpdateException other = ThrowOnSaveInterceptor.DuplicateKey("x", "artists.ix_artists_user_id");
        ThrowOnSaveInterceptor interceptor = new(other);
        FakeDbContext db = ThrowOnSaveInterceptor.CreateContext(interceptor);
        Artist artist = new() { FirstName = "Rui", LastName = "Tavares", Email = "rui@test.local" };
        db.Artists.Add(artist);
        await db.SaveChangesAsync();
        interceptor.Armed = true;

        Func<Task> act = () => new UpdateArtistHandler(db, _currentUser).Handle(
            new UpdateArtistCommand(artist.Id, new UpdateArtistRequest("Rui", "Tavares", "rui@test.local", "ana-lima")), default);

        (await act.Should().ThrowAsync<DbUpdateException>()).Which.Should().BeSameAs(other);
    }

    [Fact]
    public async Task Handle_LabelManagerWhoDoesNotOwnTheProfile_ThrowsNotFound()
    {
        // The template let any studio owner edit any artist in the studio; with no studio there is nothing to own.
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@test.local", Guid.NewGuid());
        UpdateArtistHandler sut = new(_db, FakeCurrentUser.Owner());

        Func<Task> act = () => sut.Handle(new UpdateArtistCommand(artist.Id, new UpdateArtistRequest("X", "Y", "x@test.local")), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
    // ── Bio (D16 P2) ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_Bio_IsTrimmedAndLineBreaksAreNormalised()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");

        ArtistResponse result = await CreateSut().Handle(new UpdateArtistCommand(artist.Id,
            new UpdateArtistRequest("Rui", "Tavares", "rui@studio.com", null, "  Line one\r\nLine two  ")), default);

        result.Bio.Should().Be("Line one\nLine two");
        _db.Artists.Single(a => a.Id == artist.Id).Bio.Should().Be("Line one\nLine two");
    }

    [Fact]
    public async Task Handle_BlankBio_ClearsIt()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        artist.Bio = "Old bio";
        await _db.SaveChangesAsync();

        await CreateSut().Handle(new UpdateArtistCommand(artist.Id,
            new UpdateArtistRequest("Rui", "Tavares", "rui@studio.com", null, "   ")), default);

        _db.Artists.Single(a => a.Id == artist.Id).Bio.Should().BeNull();
    }

    [Fact]
    public async Task Handle_SuspendedOwner_ThrowsForbidden_AndNothingChanges()
    {
        FakeCurrentUser owner = FakeCurrentUser.Artist();
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com", owner.UserId);
        artist.Suspend("test", DateTime.UtcNow);
        await _db.SaveChangesAsync();

        Func<Task> act = () => new UpdateArtistHandler(_db, owner).Handle(new UpdateArtistCommand(artist.Id,
            new UpdateArtistRequest("Renamed", "Tavares", "rui@studio.com")), default);

        await act.Should().ThrowAsync<ForbiddenException>();
        _db.Artists.Single(a => a.Id == artist.Id).FirstName.Should().Be("Rui");
    }
}
