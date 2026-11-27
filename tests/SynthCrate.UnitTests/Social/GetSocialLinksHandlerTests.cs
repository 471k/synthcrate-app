using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Social.Queries;
using SynthCrate.Contracts.Responses.Social;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Social;

public class GetSocialLinksHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ISocialOAuthProviderFactory _providerFactory = Substitute.For<ISocialOAuthProviderFactory>();
    private readonly ISocialBioCheckerFactory _checkerFactory = Substitute.For<ISocialBioCheckerFactory>();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Artist();
    private readonly Guid _artistId;

    public GetSocialLinksHandlerTests()
    {
        // The subject is an artist the caller owns (Artist.UserId); the template used a studio subject (gone in P2).
        Artist own = new() { UserId = _user.UserId, FirstName = "Ana", LastName = "Kola", Email = $"{Guid.NewGuid():N}@test.local" };
        _db.Artists.Add(own);
        _db.SaveChanges();
        _artistId = own.Id;

        ISocialOAuthProvider provider = Substitute.For<ISocialOAuthProvider>();
        provider.IsConfigured.Returns(true);
        _providerFactory.GetProvider(Arg.Any<SocialPlatform>()).Returns(provider);

        ISocialBioChecker checker = Substitute.For<ISocialBioChecker>();
        checker.IsSupported.Returns(true);
        _checkerFactory.GetChecker(Arg.Any<SocialPlatform>()).Returns(checker);
    }

    private GetSocialLinksHandler CreateSut() => new(_db, _user, _providerFactory, _checkerFactory);

    [Fact]
    public async Task Handle_ReturnsOneRowPerPlatform_EvenWithNoLinksYet()
    {
        List<SocialLinkStatusResponse> result = await CreateSut().Handle(
            new GetSocialLinksQuery(SocialLinkSubjectType.Artist, _artistId), default);

        result.Should().HaveCount(Enum.GetValues<SocialPlatform>().Length);
        result.Should().OnlyContain(r => r.IsVerified == false && r.Handle == null);
    }

    [Fact]
    public async Task Handle_ExistingVerifiedLink_ReportedInResult()
    {
        _db.SocialAccountLinks.Add(new SocialAccountLink
        {
            SubjectType = SocialLinkSubjectType.Artist,
            SubjectId = _artistId,
            Platform = SocialPlatform.Instagram,
            Handle = "studiohandle",
            IsVerified = true,
            VerifiedAt = DateTime.UtcNow,
            VerificationMethod = SocialVerificationMethod.OAuthConnect,
        });
        await _db.SaveChangesAsync();

        List<SocialLinkStatusResponse> result = await CreateSut().Handle(
            new GetSocialLinksQuery(SocialLinkSubjectType.Artist, _artistId), default);

        SocialLinkStatusResponse igRow = result.Single(r => r.Platform == "Instagram");
        igRow.Handle.Should().Be("studiohandle");
        igRow.IsVerified.Should().BeTrue();
        igRow.VerificationMethod.Should().Be("OAuthConnect");
    }

    [Fact]
    public async Task Handle_AnotherCreatorsLinks_NotVisible()
    {
        Artist other = new() { UserId = Guid.NewGuid(), FirstName = "Other", LastName = "Creator", Email = "other@test.local" };
        _db.Artists.Add(other);
        Guid otherArtistId = other.Id;
        _db.SocialAccountLinks.Add(new SocialAccountLink
        {
            SubjectType = SocialLinkSubjectType.Artist,
            SubjectId = otherArtistId,
            Platform = SocialPlatform.Instagram,
            Handle = "someone-elses-profile",
            IsVerified = true,
        });
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().Handle(
            new GetSocialLinksQuery(SocialLinkSubjectType.Artist, otherArtistId), default);

        // The caller owns _artistId, not otherArtistId: SocialSubjectGuard answers 404, never the links.
        await act.Should().ThrowAsync<NotFoundException>();
    }
}
