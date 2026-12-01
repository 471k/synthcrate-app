using System.Text.RegularExpressions;
using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Common.Images;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Catalog;

/// <summary>D18 P1–P2: release cover keys (CV3), the shared prefix rule, the cover validators and the domain method.</summary>
public class ReleaseCoverTests
{
    // ── Keys ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Keys_ContainOnlyHexSlashesDotsAndTheFixedWords()
    {
        Guid releaseId = Guid.NewGuid();
        string uploadId = ReleaseCoverKeys.NewUploadId("png");
        string[] keys = [ReleaseCoverKeys.Incoming(releaseId, uploadId), ReleaseCoverKeys.Final(releaseId, "jpg")];

        uploadId.Should().MatchRegex(CompleteReleaseCoverUploadValidator.UploadIdPattern);
        foreach (string key in keys)
        {
            string rest = Regex.Replace(key, "images|releases|incoming|cover|jpg|png|webp", "");
            rest.Should().MatchRegex("^[0-9a-f/.]+$", key);
            key.Should().StartWith(ReleaseCoverKeys.OwnedPrefix(releaseId));
        }
        keys[0].Should().Be($"images/releases/{releaseId:N}/incoming/{uploadId}");
        keys[1].Should().MatchRegex($"^images/releases/{releaseId:N}/cover/[0-9a-f]{{32}}\\.jpg$");
    }

    [Fact]
    public void IsOwnedBy_OnlyKeysUnderTheReleasesOwnPrefix()
    {
        Guid releaseId = Guid.NewGuid();

        ReleaseCoverKeys.IsOwnedBy(releaseId, $"images/releases/{releaseId:N}/cover/a.jpg").Should().BeTrue();
        ReleaseCoverKeys.IsOwnedBy(releaseId, $"images/releases/{Guid.NewGuid():N}/cover/a.jpg").Should().BeFalse();
        ReleaseCoverKeys.IsOwnedBy(releaseId, $"images/creators/{releaseId:N}/photo/a.jpg").Should().BeFalse();
        ReleaseCoverKeys.IsOwnedBy(releaseId, null).Should().BeFalse();
    }

    [Fact]
    public void CoverUrl_IsComputedFromTheKey_AndNullWithoutOne()
    {
        IR2Service r2 = Substitute.For<IR2Service>();
        r2.GetPublicUrl("images/releases/a/cover/b.jpg").Returns("https://cdn/images/releases/a/cover/b.jpg");

        ReleaseCoverUrls.Of(r2, "images/releases/a/cover/b.jpg").Should().Be("https://cdn/images/releases/a/cover/b.jpg");
        ReleaseCoverUrls.Of(r2, null).Should().BeNull();
        ReleaseCoverUrls.Of(r2, "").Should().BeNull();
    }

    // ── CV3: the shared prefix rule, with bare keys ───────────────────────────

    [Fact]
    public async Task DeleteIfUnderPrefix_DeletesABareKeyUnderThePrefix()
    {
        Guid releaseId = Guid.NewGuid();
        string key = ReleaseCoverKeys.Final(releaseId, "jpg");
        IR2Service r2 = Substitute.For<IR2Service>();

        await PublicImageUpload.DeleteIfUnderPrefixAsync(r2, ReleaseCoverKeys.OwnedPrefix(releaseId), key, default);

        await r2.Received(1).DeleteAsync(key, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("other-release")]
    [InlineData("external-url")]
    [InlineData("empty")]
    public async Task DeleteIfUnderPrefix_LeavesAnythingElse(string which)
    {
        Guid releaseId = Guid.NewGuid();
        IR2Service r2 = Substitute.For<IR2Service>();
        string? value = which switch
        {
            "other-release" => ReleaseCoverKeys.Final(Guid.NewGuid(), "jpg"),
            "external-url" => $"https://elsewhere.example/images/releases/{releaseId:N}/cover/x.jpg",
            _ => "",
        };

        await PublicImageUpload.DeleteIfUnderPrefixAsync(r2, ReleaseCoverKeys.OwnedPrefix(releaseId), value, default);

        await r2.DidNotReceiveWithAnyArgs().DeleteAsync(default!, default);
    }

    [Fact]
    public void ExtensionOf_ReadsTheUploadIdsExtension() =>
        PublicImageUpload.ExtensionOf("0123456789abcdef0123456789abcdef.webp").Should().Be("webp");

    // ── Validators ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("image/jpeg", true)]
    [InlineData("image/png", true)]
    [InlineData("image/webp", true)]
    [InlineData("image/gif", false)]
    [InlineData("image/svg+xml", false)]
    [InlineData("", false)]
    public void StartValidator_ContentType(string contentType, bool valid)
    {
        StartReleaseCoverUploadValidator sut = new();
        StartReleaseCoverUploadCommand command = new(Guid.NewGuid(), contentType);

        if (valid) sut.ShouldBeValid(command);
        else sut.ShouldFailOn(command, "ContentType");
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef.jpg", true)]
    [InlineData("0123456789abcdef0123456789abcdef.png", true)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF.jpg", false)]
    [InlineData("0123456789abcdef0123456789abcdef.gif", false)]
    [InlineData("../0123456789abcdef0123456789abcd.jpg", false)]
    [InlineData("0123456789abcdef0123456789abcdef.jpg/x", false)]
    [InlineData("", false)]
    public void CompleteValidator_UploadId(string uploadId, bool valid)
    {
        CompleteReleaseCoverUploadValidator sut = new();
        CompleteReleaseCoverUploadCommand command = new(Guid.NewGuid(), uploadId);

        if (valid) sut.ShouldBeValid(command);
        else sut.ShouldFailOn(command, "UploadId");
    }

    [Fact]
    public void Validators_AnEmptyReleaseId_Fails()
    {
        new StartReleaseCoverUploadValidator().ShouldFailOn(new StartReleaseCoverUploadCommand(Guid.Empty, "image/png"), "ReleaseId");
        new CompleteReleaseCoverUploadValidator().ShouldFailOn(
            new CompleteReleaseCoverUploadCommand(Guid.Empty, "0123456789abcdef0123456789abcdef.png"), "ReleaseId");
        new RemoveReleaseCoverValidator().ShouldFailOn(new RemoveReleaseCoverCommand(Guid.Empty), "ReleaseId");
    }

    // ── Domain ────────────────────────────────────────────────────────────────

    [Fact]
    public void SetCover_SetsAndClearsTheKey_AndTouchesUpdatedAt()
    {
        Release release = new(Guid.NewGuid(), "R", "r");
        DateTime first = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        release.SetCover("images/releases/a/cover/b.jpg", first);
        release.CoverObjectKey.Should().Be("images/releases/a/cover/b.jpg");
        release.UpdatedAt.Should().Be(first);

        release.SetCover(null, first.AddMinutes(1));
        release.CoverObjectKey.Should().BeNull();
        release.UpdatedAt.Should().Be(first.AddMinutes(1));
    }
}
