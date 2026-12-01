using Amazon.S3;
using FluentAssertions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Infrastructure.Services;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Services;

/// <summary>
/// One test per reference source of the Phase 0 table (11 columns). If a source is dropped from
/// StoredObjectReferenceReader, its test fails: the sweep would otherwise treat that column's objects as
/// orphans and delete live files. FakeDbContext applies no query filters, so the tenant and soft-delete
/// behaviour under the real filters is proved in StoredObjectReferenceReaderIntegrationTests instead.
/// </summary>
public class StoredObjectReferenceReaderTests
{
    private const string Address = "https://media.example.com";
    private const string OldAddress = "https://bucket.old-worker.example.dev";

    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly Guid _studioId = Guid.NewGuid();

    private readonly R2Service _r2 = new(Substitute.For<IAmazonS3>(), Options.Create(new R2Options
    {
        BucketName = "test-bucket",
        PublicUrl = Address,
        LegacyPublicUrls = [OldAddress],
    }));

    private Task<StoredObjectReferences> Read() => new StoredObjectReferenceReader(_db, _r2).ReadAsync(default);

    private string Key(string area) => $"{_studioId}/{area}/{Guid.NewGuid()}.jpg";

    private static string Url(string key) => $"{Address}/{key}";

    // Source 1 (the portfolio image URL) went with the template portfolio (UX5, 2026-11-28). The general rules below
    // are exercised through a creator's profile photo (source 9) instead.
    private static Artist ProfilePhoto(string url, DateTime? deletedAt = null) =>
        new() { FirstName = "A", LastName = "B", Email = $"{Guid.NewGuid():N}@test.local", ProfileImageUrl = url, DeletedAt = deletedAt };

    [Fact]
    public async Task Source6_FeedbackReport_EveryAttachment()
    {
        string key = Key("feedback/pending/s");
        _db.FeedbackReports.Add(FeedbackReport.Create(Guid.NewGuid(), "label_manager", FeedbackType.BugReport, "t", "b", [Url(key)]));
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    [Fact]
    public async Task Source9_ArtistProfileImage()
    {
        string key = Key("artists");
        _db.Artists.Add(new Artist { FirstName = "A", LastName = "B", Email = "a@b.test", ProfileImageUrl = Url(key) });
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    [Fact]
    public async Task Source10_ArtistAvatar()
    {
        string key = Key("artists");
        _db.Artists.Add(new Artist { FirstName = "A", LastName = "B", Email = "a@b.test", AvatarUrl = Url(key) });
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    [Fact]
    public async Task Source13_ArtistHeaderImage()
    {
        string key = Key("images/creators/a/header");
        _db.Artists.Add(new Artist { FirstName = "A", LastName = "B", Email = "a@b.test", HeaderImageUrl = Url(key) });
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    [Fact]
    public async Task Source14_ReleaseCoverKey()
    {
        string key = $"images/releases/{Guid.NewGuid():N}/cover/{Guid.NewGuid():N}.jpg";
        Release release = new(Guid.NewGuid(), "R", $"r-{Guid.NewGuid():N}");
        release.SetCover(key, DateTime.UtcNow);
        _db.Releases.Add(release);
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    [Fact]
    public async Task Source14_SoftDeletedReleasesCover_StillProtectsIt()
    {
        string key = $"images/releases/{Guid.NewGuid():N}/cover/{Guid.NewGuid():N}.jpg";
        Release release = new(Guid.NewGuid(), "R", $"r-{Guid.NewGuid():N}") { DeletedAt = DateTime.UtcNow };
        release.SetCover(key, DateTime.UtcNow);
        _db.Releases.Add(release);
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    [Fact]
    public async Task Source13_SoftDeletedArtistsHeaderImage_StillProtectsIt()
    {
        string key = Key("images/creators/a/header");
        _db.Artists.Add(new Artist { FirstName = "A", LastName = "B", Email = "a@b.test", HeaderImageUrl = Url(key), DeletedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    [Fact]
    public async Task Source11_StudioCoverImage()
    {
        string key = Key("cover");
        _db.Studios.Add(new Studio { Id = _studioId, Name = "S", Slug = $"s-{Guid.NewGuid():N}", OwnerEmail = "o@s.test", CoverImageUrl = Url(key) });
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    // The next three were rewritten in the extraction (2026-11-25): the template exercised them through
    // TattooRecord, DesignRevision and AppointmentAttachment, which were removed with the tattoo domain.
    [Fact]
    public async Task SoftDeletedRow_StillProtectsItsObject()
    {
        string key = Key("profile");
        _db.Artists.Add(ProfilePhoto(Url(key), DateTime.UtcNow));
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    [Fact]
    public async Task OneObjectInTwoRows_IsReferencedWhileAnyRowRemains()
    {
        string key = Key("profile");
        Artist artist = ProfilePhoto(Url(key));
        _db.Artists.Add(artist);
        _db.FeedbackReports.Add(FeedbackReport.Create(Guid.NewGuid(), "label_manager", FeedbackType.BugReport, "t", "b", [Url(key)]));
        await _db.SaveChangesAsync();

        _db.Artists.Remove(artist);
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    [Fact]
    public async Task ASourceThatCannotBeRead_Throws_NeverReportsUnreferenced()
    {
        IAppDbContext broken = Substitute.For<IAppDbContext>();
        broken.Artists.Returns(_db.Artists);
        broken.FeedbackReports.Returns(_ => throw new InvalidOperationException("database unreachable"));

        Func<Task> act = () => new StoredObjectReferenceReader(broken, _r2).ReadAsync(default);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task UnreferencedKey_IsNotReferenced()
    {
        string stored = Key("profile");
        _db.Artists.Add(ProfilePhoto(Url(stored)));
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(Key("profile")).Should().BeFalse();
    }

    [Fact]
    public async Task OldAddress_ProtectsTheSameKey()
    {
        string key = Key("profile");
        _db.Artists.Add(ProfilePhoto($"{OldAddress}/{key}"));
        await _db.SaveChangesAsync();

        (await Read()).IsReferenced(key).Should().BeTrue();
    }

    // An address nobody recorded in LegacyPublicUrls must still protect its object: deleting a live file
    // because its row holds an unfamiliar host is the failure this whole feature exists to avoid.
    [Fact]
    public async Task UnknownAddress_StillProtectsThePathAsAKey_AndIsCounted()
    {
        string key = Key("profile");
        _db.Artists.Add(ProfilePhoto($"https://unrecorded.example.net/{key}?v=2"));
        await _db.SaveChangesAsync();

        StoredObjectReferences refs = await Read();

        refs.IsReferenced(key).Should().BeTrue();
        refs.ValuesOnNoKnownAddress.Should().Be(1);
    }

    [Fact]
    public async Task ExternalLink_IsToleratedNotFailed()
    {
        _db.Artists.Add(ProfilePhoto("https://instagram.example/p/abc"));
        _db.Artists.Add(ProfilePhoto(""));
        await _db.SaveChangesAsync();

        StoredObjectReferences refs = await Read();

        refs.ValuesRead.Should().Be(1);
        refs.ValuesOnNoKnownAddress.Should().Be(1);
    }

    [Theory]
    [InlineData("https://media.example.com/s1/portfolio/a.jpg", true)]
    [InlineData("https://media.example.com/s1/portfolio/a.jpg?v=2", true)]
    [InlineData("https://media.example.com/s1/portfolio/a.jpg#frag", true)]
    [InlineData("https://unrecorded.example.net/s1/portfolio/a.jpg", true)]
    [InlineData("s1/portfolio/a.jpg", true)]
    [InlineData("/s1/portfolio/a.jpg", false)]
    [InlineData("//media.example.com/s1/portfolio/a.jpg", false)]
    public void CandidateKeys_DecodableShapes(string stored, bool protects)
    {
        StoredObjectReferenceReader.CandidateKeys(stored, _r2).Contains("s1/portfolio/a.jpg").Should().Be(protects);
    }

    [Theory]
    [InlineData("https://media.example.com/s1/portfolio/a.jpg", "s1/portfolio/a.jpg")]
    [InlineData("https://MEDIA.example.com/s1/portfolio/a.jpg", "s1/portfolio/a.jpg")]
    [InlineData("https://other.example:8443/s1/a.jpg#x", "s1/a.jpg")]
    [InlineData("s1/portfolio/a.jpg", "s1/portfolio/a.jpg")]
    public void CandidateKeys_IncludeTheKeyBehindTheAddress(string value, string expectedKey)
    {
        StoredObjectReferenceReader.CandidateKeys(value, _r2).Should().Contain(expectedKey);
    }
}
