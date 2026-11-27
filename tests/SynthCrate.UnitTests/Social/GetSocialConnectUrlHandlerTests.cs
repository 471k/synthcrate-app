using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Social.Queries;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Social;

public class GetSocialConnectUrlHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ISocialOAuthProviderFactory _providerFactory = Substitute.For<ISocialOAuthProviderFactory>();
    private readonly ISocialOAuthStateSigner _stateSigner = Substitute.For<ISocialOAuthStateSigner>();
    private readonly ISocialOAuthProvider _provider = Substitute.For<ISocialOAuthProvider>();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Artist();
    private readonly Guid _artistId;

    public GetSocialConnectUrlHandlerTests()
    {
        // The subject is an artist the caller owns (Artist.UserId); the template used a studio subject (gone in P2).
        Artist own = new() { UserId = _user.UserId, FirstName = "Ana", LastName = "Kola", Email = $"{Guid.NewGuid():N}@test.local" };
        _db.Artists.Add(own);
        _db.SaveChanges();
        _artistId = own.Id;
        _providerFactory.GetProvider(Arg.Any<SocialPlatform>()).Returns(_provider);
    }

    private GetSocialConnectUrlHandler CreateSut() => new(_db, _providerFactory, _stateSigner, _user);

    [Fact]
    public async Task Handle_ArtistInstagram_ThrowsBusinessRuleViolationException()
    {
        Func<Task> act = () => CreateSut().Handle(
            new GetSocialConnectUrlQuery(SocialLinkSubjectType.Artist, Guid.NewGuid(), SocialPlatform.Instagram), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task Handle_ProviderNotConfigured_ThrowsConflictException()
    {
        _provider.IsConfigured.Returns(false);

        Func<Task> act = () => CreateSut().Handle(
            new GetSocialConnectUrlQuery(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.Facebook), default);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Handle_ArtistTheCallerDoesNotOwn_ThrowsNotFoundException()
    {
        Func<Task> act = () => CreateSut().Handle(
            new GetSocialConnectUrlQuery(SocialLinkSubjectType.Artist, Guid.NewGuid(), SocialPlatform.TikTok), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_Valid_ReturnsProviderAuthorizationUrlSignedWithSubjectState()
    {
        _provider.IsConfigured.Returns(true);
        _provider.BuildAuthorizationUrl("signed-state").Returns("https://tiktok.com/authorize?state=signed-state");
        _stateSigner.Sign(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.TikTok).Returns("signed-state");

        var result = await CreateSut().Handle(
            new GetSocialConnectUrlQuery(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.TikTok), default);

        result.AuthUrl.Should().Be("https://tiktok.com/authorize?state=signed-state");
    }
}
