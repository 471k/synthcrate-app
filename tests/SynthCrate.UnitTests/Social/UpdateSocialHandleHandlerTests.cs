using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Social.Commands;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Social;

public class UpdateSocialHandleHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Artist();
    private readonly Guid _artistId;

    public UpdateSocialHandleHandlerTests()
    {
        // The subject is an artist the caller owns (Artist.UserId); the template used a studio subject (gone in P2).
        Artist own = new() { UserId = _user.UserId, FirstName = "Ana", LastName = "Kola", Email = $"{Guid.NewGuid():N}@test.local" };
        _db.Artists.Add(own);
        _db.SaveChanges();
        _artistId = own.Id;
    }

    private UpdateSocialHandleHandler CreateSut() => new(_db, _user);

    [Fact]
    public async Task Handle_NoExistingLink_CreatesUnverifiedLink()
    {
        await CreateSut().Handle(
            new UpdateSocialHandleCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.X, "@myhandle"), default);

        SocialAccountLink link = _db.SocialAccountLinks.Single();
        link.Handle.Should().Be("myhandle"); // leading '@' stripped
        link.IsVerified.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_ChangingHandleOnVerifiedLink_UnverifiesIt()
    {
        _db.SocialAccountLinks.Add(new SocialAccountLink
        {
            SubjectType = SocialLinkSubjectType.Artist,
            SubjectId = _artistId,
            Platform = SocialPlatform.X,
            Handle = "oldhandle",
            IsVerified = true,
            VerifiedAt = DateTime.UtcNow,
            VerificationMethod = SocialVerificationMethod.ManualBioCode,
        });
        await _db.SaveChangesAsync();

        await CreateSut().Handle(
            new UpdateSocialHandleCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.X, "newhandle"), default);

        SocialAccountLink link = _db.SocialAccountLinks.Single();
        link.Handle.Should().Be("newhandle");
        link.IsVerified.Should().BeFalse();
        link.VerifiedAt.Should().BeNull();
        link.VerificationMethod.Should().BeNull();
    }

    [Fact]
    public async Task Handle_SettingSameHandleAgain_LeavesVerificationUntouched()
    {
        _db.SocialAccountLinks.Add(new SocialAccountLink
        {
            SubjectType = SocialLinkSubjectType.Artist,
            SubjectId = _artistId,
            Platform = SocialPlatform.X,
            Handle = "samehandle",
            IsVerified = true,
            VerifiedAt = DateTime.UtcNow,
            VerificationMethod = SocialVerificationMethod.ManualBioCode,
        });
        await _db.SaveChangesAsync();

        await CreateSut().Handle(
            new UpdateSocialHandleCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.X, "samehandle"), default);

        _db.SocialAccountLinks.Single().IsVerified.Should().BeTrue();
    }
}
