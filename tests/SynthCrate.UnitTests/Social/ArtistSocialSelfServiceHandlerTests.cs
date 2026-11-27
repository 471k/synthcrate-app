using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SynthCrate.Application.Social.Commands;
using SynthCrate.Application.Social.Queries;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Social;

/// <summary>
/// The ownership matrix for the artist-scoped connect/verify/disconnect operations (P2.5): a creator may act on
/// their OWN profile only, an admin on any; everyone else, a label manager included, gets the same 404 as an id
/// that does not exist (OwnershipGuard: never 403, so ids can't be probed). The template let a studio owner act on
/// any artist in their studio and answered a colleague with 403; both went with tenancy (P2).
/// </summary>
public class ArtistSocialSelfServiceHandlerTests
{
    public const string SocialConnectUrl = "social-connect-url";
    public const string SocialHandle = "social-handle";
    public const string SocialRequestCode = "social-request-code";
    public const string SocialVerifyCode = "social-verify-code";
    public const string SocialDisconnect = "social-disconnect";

    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ISocialOAuthProviderFactory _providerFactory = Substitute.For<ISocialOAuthProviderFactory>();
    private readonly ISocialOAuthProvider _provider = Substitute.For<ISocialOAuthProvider>();
    private readonly ISocialOAuthStateSigner _socialSigner = Substitute.For<ISocialOAuthStateSigner>();
    private readonly ISocialBioCheckerFactory _checkerFactory = Substitute.For<ISocialBioCheckerFactory>();
    private readonly ISocialBioChecker _checker = Substitute.For<ISocialBioChecker>();

    public ArtistSocialSelfServiceHandlerTests()
    {
        _provider.IsConfigured.Returns(true);
        _providerFactory.GetProvider(Arg.Any<SocialPlatform>()).Returns(_provider);
        _checker.IsSupported.Returns(true);
        _checker.BioContainsCodeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _checkerFactory.GetChecker(Arg.Any<SocialPlatform>()).Returns(_checker);
    }

    public static IEnumerable<object[]> Operations() =>
    [
        [SocialConnectUrl],
        [SocialHandle], [SocialRequestCode], [SocialVerifyCode], [SocialDisconnect],
    ];

    /// <summary>An artist with a TikTok link that already has a handle and a live pending code, so every operation can succeed.</summary>
    private async Task<Artist> SeedArtist(Guid? userId)
    {
        Artist artist = new()
        {
            UserId = userId,
            FirstName = "Rui",
            LastName = "Tavares",
            Email = $"{Guid.NewGuid():N}@test.local",
        };
        _db.Artists.Add(artist);
        _db.SocialAccountLinks.Add(new SocialAccountLink
        {
            SubjectType = SocialLinkSubjectType.Artist,
            SubjectId = artist.Id,
            Platform = SocialPlatform.TikTok,
            Handle = "original",
            PendingVerificationCode = "SYNTH-ABC123",
            PendingCodeExpiresAt = DateTime.UtcNow.AddHours(1),
        });
        await _db.SaveChangesAsync();
        return artist;
    }

    private Task Run(string operation, FakeCurrentUser user, Guid artistId) => operation switch
    {
        SocialConnectUrl => new GetSocialConnectUrlHandler(_db, _providerFactory, _socialSigner, user)
            .Handle(new GetSocialConnectUrlQuery(SocialLinkSubjectType.Artist, artistId, SocialPlatform.TikTok), default),
        SocialHandle => new UpdateSocialHandleHandler(_db, user)
            .Handle(new UpdateSocialHandleCommand(SocialLinkSubjectType.Artist, artistId, SocialPlatform.TikTok, "changed"), default),
        SocialRequestCode => new RequestSocialVerificationCodeHandler(_db, _checkerFactory, user)
            .Handle(new RequestSocialVerificationCodeCommand(SocialLinkSubjectType.Artist, artistId, SocialPlatform.TikTok), default),
        SocialVerifyCode => new VerifySocialBioCodeHandler(_db, _checkerFactory, user, NullLogger<VerifySocialBioCodeHandler>.Instance)
            .Handle(new VerifySocialBioCodeCommand(SocialLinkSubjectType.Artist, artistId, SocialPlatform.TikTok), default),
        SocialDisconnect => new DisconnectSocialAccountHandler(_db, user)
            .Handle(new DisconnectSocialAccountCommand(SocialLinkSubjectType.Artist, artistId, SocialPlatform.TikTok), default),
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
    };

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task ArtistActingOnTheirOwnProfile_Succeeds(string operation)
    {
        Guid userId = Guid.NewGuid();
        Artist own = await SeedArtist(userId);

        Func<Task> act = () => Run(operation, new FakeCurrentUser(userId, "creator"), own.Id);

        await act.Should().NotThrowAsync();
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task CreatorActingOnAnotherCreator_IsNotFound(string operation)
    {
        Artist other = await SeedArtist(Guid.NewGuid());
        FakeCurrentUser caller = new(Guid.NewGuid(), "creator");

        Func<Task> act = () => Run(operation, caller, other.Id);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Admin_CanActOnAnyArtist(string operation)
    {
        Artist any = await SeedArtist(Guid.NewGuid());

        Func<Task> asAdmin = () => Run(operation, FakeCurrentUser.Admin(), any.Id);

        await asAdmin.Should().NotThrowAsync();
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task LabelManager_IsNotFoundOnSomeoneElsesArtist(string operation)
    {
        // The template let a studio owner act on any artist in the studio; with no studio there is nothing to own.
        Artist other = await SeedArtist(Guid.NewGuid());

        Func<Task> act = () => Run(operation, FakeCurrentUser.Owner(), other.Id);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task LabelManagerWhoAlsoHasACreatorProfile_ActsOnlyOnTheirOwn(string operation)
    {
        Guid userId = Guid.NewGuid();
        Artist own = await SeedArtist(userId);
        Artist other = await SeedArtist(Guid.NewGuid());
        FakeCurrentUser caller = new(userId, "label_manager");

        Func<Task> onOther = () => Run(operation, caller, other.Id);
        Func<Task> onOwn = () => Run(operation, caller, own.Id);

        await onOther.Should().ThrowAsync<NotFoundException>();
        await onOwn.Should().NotThrowAsync();
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task AnArtistIdThatDoesNotResolve_IsNotFound(string operation)
    {
        Func<Task> act = () => Run(operation, new FakeCurrentUser(Guid.NewGuid(), "creator"), Guid.NewGuid());

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task RefusedHandleUpdate_LeavesTheOtherCreatorsLinkUntouched()
    {
        Artist colleague = await SeedArtist(Guid.NewGuid());

        Func<Task> act = () => Run(SocialHandle, new FakeCurrentUser(Guid.NewGuid(), "creator"), colleague.Id);

        await act.Should().ThrowAsync<NotFoundException>();
        _db.SocialAccountLinks.Single(l => l.SubjectId == colleague.Id).Handle.Should().Be("original");
    }

    [Fact]
    public async Task RefusedDisconnect_LeavesAVerifiedLinkVerified()
    {
        Artist colleague = await SeedArtist(Guid.NewGuid());
        SocialAccountLink link = _db.SocialAccountLinks.Single(l => l.SubjectId == colleague.Id);
        link.IsVerified = true;
        await _db.SaveChangesAsync();

        Func<Task> act = () => Run(SocialDisconnect, new FakeCurrentUser(Guid.NewGuid(), "creator"), colleague.Id);

        await act.Should().ThrowAsync<NotFoundException>();
        _db.SocialAccountLinks.Single(l => l.SubjectId == colleague.Id).IsVerified.Should().BeTrue();
    }

    [Fact]
    public async Task RefusedConnectUrl_NeverSignsAStateForTheOtherCreator()
    {
        Artist colleague = await SeedArtist(Guid.NewGuid());

        Func<Task> socialAct = () => Run(SocialConnectUrl, new FakeCurrentUser(Guid.NewGuid(), "creator"), colleague.Id);

        await socialAct.Should().ThrowAsync<NotFoundException>();
        _socialSigner.DidNotReceiveWithAnyArgs().Sign(default, default, default);
    }

    [Theory]
    [InlineData(SocialHandle)]
    [InlineData(SocialRequestCode)]
    [InlineData(SocialVerifyCode)]
    public async Task ArtistInstagramThroughTheGenericPath_IsRejectedLikeConnectUrlAndDisconnectAlreadyAre(string operation)
    {
        Guid userId = Guid.NewGuid();
        Artist own = await SeedArtist(userId);
        FakeCurrentUser user = new(userId, "creator");

        Func<Task> act = () => operation switch
        {
            SocialHandle => new UpdateSocialHandleHandler(_db, user)
                .Handle(new UpdateSocialHandleCommand(SocialLinkSubjectType.Artist, own.Id, SocialPlatform.Instagram, "x"), default),
            SocialRequestCode => new RequestSocialVerificationCodeHandler(_db, _checkerFactory, user)
                .Handle(new RequestSocialVerificationCodeCommand(SocialLinkSubjectType.Artist, own.Id, SocialPlatform.Instagram), default),
            _ => new VerifySocialBioCodeHandler(_db, _checkerFactory, user, NullLogger<VerifySocialBioCodeHandler>.Instance)
                .Handle(new VerifySocialBioCodeCommand(SocialLinkSubjectType.Artist, own.Id, SocialPlatform.Instagram), default),
        };

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
        _db.SocialAccountLinks.Any(l => l.Platform == SocialPlatform.Instagram).Should().BeFalse();
    }
}
