using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SynthCrate.Application.Social.Commands;
using SynthCrate.Contracts.Responses.Social;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Social;

public class VerifySocialBioCodeHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ISocialBioCheckerFactory _checkerFactory = Substitute.For<ISocialBioCheckerFactory>();
    private readonly ISocialBioChecker _checker = Substitute.For<ISocialBioChecker>();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Artist();
    private readonly Guid _artistId;

    public VerifySocialBioCodeHandlerTests()
    {
        // The subject is an artist the caller owns (Artist.UserId); the template used a studio subject (gone in P2).
        Artist own = new() { UserId = _user.UserId, FirstName = "Ana", LastName = "Kola", Email = $"{Guid.NewGuid():N}@test.local" };
        _db.Artists.Add(own);
        _db.SaveChanges();
        _artistId = own.Id;
        _checker.IsSupported.Returns(true);
        _checkerFactory.GetChecker(Arg.Any<SocialPlatform>()).Returns(_checker);
    }

    private VerifySocialBioCodeHandler CreateSut() =>
        new(_db, _checkerFactory, _user, NullLogger<VerifySocialBioCodeHandler>.Instance);

    private async Task<SocialAccountLink> SeedPendingLink(DateTime? expiresAt = null)
    {
        SocialAccountLink link = new()
        {
            SubjectType = SocialLinkSubjectType.Artist,
            SubjectId = _artistId,
            Platform = SocialPlatform.YouTube,
            Handle = "studio",
            PendingVerificationCode = "SYNTH-ABC123",
            PendingCodeExpiresAt = expiresAt ?? DateTime.UtcNow.AddHours(1),
        };
        _db.SocialAccountLinks.Add(link);
        await _db.SaveChangesAsync();
        return link;
    }

    [Fact]
    public async Task Handle_NoPendingCode_ThrowsBusinessRuleViolationException()
    {
        Func<Task> act = () => CreateSut().Handle(
            new VerifySocialBioCodeCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.YouTube), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task Handle_ExpiredCode_ThrowsBusinessRuleViolationException()
    {
        await SeedPendingLink(expiresAt: DateTime.UtcNow.AddHours(-1));

        Func<Task> act = () => CreateSut().Handle(
            new VerifySocialBioCodeCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.YouTube), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task Handle_UnsupportedPlatform_ThrowsBusinessRuleViolationException()
    {
        await SeedPendingLink();
        _checker.IsSupported.Returns(false);

        Func<Task> act = () => CreateSut().Handle(
            new VerifySocialBioCodeCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.YouTube), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task Handle_CodeNotFoundInBio_ReturnsNotVerifiedAndKeepsPendingCode()
    {
        await SeedPendingLink();
        _checker.BioContainsCodeAsync("studio", "SYNTH-ABC123", Arg.Any<CancellationToken>()).Returns(false);

        SocialVerifyResultResponse result = await CreateSut().Handle(
            new VerifySocialBioCodeCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.YouTube), default);

        result.Verified.Should().BeFalse();
        result.FailureReason.Should().NotBeNullOrEmpty();
        _db.SocialAccountLinks.Single().PendingVerificationCode.Should().Be("SYNTH-ABC123");
    }

    [Fact]
    public async Task Handle_CodeFoundInBio_VerifiesAndClearsPendingCode()
    {
        await SeedPendingLink();
        _checker.BioContainsCodeAsync("studio", "SYNTH-ABC123", Arg.Any<CancellationToken>()).Returns(true);

        SocialVerifyResultResponse result = await CreateSut().Handle(
            new VerifySocialBioCodeCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.YouTube), default);

        result.Verified.Should().BeTrue();

        SocialAccountLink link = _db.SocialAccountLinks.Single();
        link.IsVerified.Should().BeTrue();
        link.VerificationMethod.Should().Be(SocialVerificationMethod.ManualBioCode);
        link.PendingVerificationCode.Should().BeNull();
        link.PendingCodeExpiresAt.Should().BeNull();
        link.VerifiedAt.Should().NotBeNull();
    }
}
