using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Social.Commands;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Social;

public class RequestSocialVerificationCodeHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ISocialBioCheckerFactory _checkerFactory = Substitute.For<ISocialBioCheckerFactory>();
    private readonly ISocialBioChecker _checker = Substitute.For<ISocialBioChecker>();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Artist();
    private readonly Guid _artistId;

    public RequestSocialVerificationCodeHandlerTests()
    {
        // The subject is an artist the caller owns (Artist.UserId); the template used a studio subject (gone in P2).
        Artist own = new() { UserId = _user.UserId, FirstName = "Ana", LastName = "Kola", Email = $"{Guid.NewGuid():N}@test.local" };
        _db.Artists.Add(own);
        _db.SaveChanges();
        _artistId = own.Id;
        _checker.IsSupported.Returns(true);
        _checkerFactory.GetChecker(Arg.Any<SocialPlatform>()).Returns(_checker);
    }

    private RequestSocialVerificationCodeHandler CreateSut() => new(_db, _checkerFactory, _user);

    [Fact]
    public async Task Handle_UnsupportedPlatform_ThrowsBusinessRuleViolationException()
    {
        _checker.IsSupported.Returns(false);
        _db.SocialAccountLinks.Add(new SocialAccountLink
        {
            SubjectType = SocialLinkSubjectType.Artist,
            SubjectId = _artistId,
            Platform = SocialPlatform.TikTok,
            Handle = "studio",
        });
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().Handle(
            new RequestSocialVerificationCodeCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.TikTok), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task Handle_NoHandleSetYet_ThrowsBusinessRuleViolationException()
    {
        Func<Task> act = () => CreateSut().Handle(
            new RequestSocialVerificationCodeCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.X), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task Handle_ValidRequest_GeneratesCodeWithExpectedPrefixAndExpiry()
    {
        _db.SocialAccountLinks.Add(new SocialAccountLink
        {
            SubjectType = SocialLinkSubjectType.Artist,
            SubjectId = _artistId,
            Platform = SocialPlatform.X,
            Handle = "studio",
        });
        await _db.SaveChangesAsync();

        var result = await CreateSut().Handle(
            new RequestSocialVerificationCodeCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.X), default);

        result.Code.Should().StartWith("SYNTH-");
        result.Code.Length.Should().Be("SYNTH-".Length + 6);
        result.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddHours(48), TimeSpan.FromMinutes(1));

        SocialAccountLink link = _db.SocialAccountLinks.Single();
        link.PendingVerificationCode.Should().Be(result.Code);
        link.PendingCodeExpiresAt.Should().Be(result.ExpiresAt);
    }

    [Fact]
    public async Task Handle_ArtistThatDoesNotExistOrIsSomeoneElses_ThrowsNotFoundException()
    {
        Func<Task> act = () => CreateSut().Handle(
            new RequestSocialVerificationCodeCommand(SocialLinkSubjectType.Artist, Guid.NewGuid(), SocialPlatform.X), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
