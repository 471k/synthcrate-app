using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Social.Commands;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Social;

public class DisconnectSocialAccountHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Artist();
    private readonly Guid _artistId;

    public DisconnectSocialAccountHandlerTests()
    {
        // The subject is an artist the caller owns (Artist.UserId); the template used a studio subject (gone in P2).
        Artist own = new() { UserId = _user.UserId, FirstName = "Ana", LastName = "Kola", Email = $"{Guid.NewGuid():N}@test.local" };
        _db.Artists.Add(own);
        _db.SaveChanges();
        _artistId = own.Id;
    }

    private DisconnectSocialAccountHandler CreateSut() => new(_db, _user);

    [Fact]
    public async Task Handle_ArtistInstagram_ThrowsBusinessRuleViolationException()
    {
        // Instagram-artist disconnects must go through DisconnectInstagramCommand, which
        // also deactivates InstagramConnection — this generic path must never touch it.
        Func<Task> act = () => CreateSut().Handle(
            new DisconnectSocialAccountCommand(SocialLinkSubjectType.Artist, Guid.NewGuid(), SocialPlatform.Instagram), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task Handle_NoExistingLink_DoesNotThrow()
    {
        Func<Task> act = () => CreateSut().Handle(
            new DisconnectSocialAccountCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.TikTok), default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_VerifiedLink_ClearsVerificationButKeepsHandle()
    {
        _db.SocialAccountLinks.Add(new SocialAccountLink
        {
            SubjectType = SocialLinkSubjectType.Artist,
            SubjectId = _artistId,
            Platform = SocialPlatform.TikTok,
            Handle = "studiohandle",
            IsVerified = true,
            VerifiedAt = DateTime.UtcNow,
            VerificationMethod = SocialVerificationMethod.OAuthConnect,
            ExternalUserId = "ext-1",
            EncryptedToken = "encrypted",
            TokenExpiresAt = DateTime.UtcNow.AddDays(30),
        });
        await _db.SaveChangesAsync();

        await CreateSut().Handle(
            new DisconnectSocialAccountCommand(SocialLinkSubjectType.Artist, _artistId, SocialPlatform.TikTok), default);

        SocialAccountLink link = _db.SocialAccountLinks.Single();
        link.Handle.Should().Be("studiohandle");
        link.IsVerified.Should().BeFalse();
        link.VerifiedAt.Should().BeNull();
        link.VerificationMethod.Should().BeNull();
        link.ExternalUserId.Should().BeNull();
        link.EncryptedToken.Should().BeNull();
        link.TokenExpiresAt.Should().BeNull();
    }

    [Fact]
    public async Task Handle_ArtistTheCallerDoesNotOwn_ThrowsNotFoundException()
    {
        Func<Task> act = () => CreateSut().Handle(
            new DisconnectSocialAccountCommand(SocialLinkSubjectType.Artist, Guid.NewGuid(), SocialPlatform.X), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
