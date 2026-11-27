using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SynthCrate.Application.Social.Commands;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

/// <summary>
/// Covers the anonymous OAuth-callback path (ExchangeSocialOAuthCodeCommand) against a real database. The subject is
/// always an artist (the studio subject went with the studios, P2); an inactive or soft-deleted artist is refused,
/// which replaced the template's suspended-studio check. Uses a stub ISocialOAuthProvider so no real network calls
/// happen.
/// </summary>
[Collection("Database")]
public class SocialVerificationIntegrationTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task ExchangeSocialOAuthCode_ActiveArtist_WritesVerifiedSocialAccountLinkAndKeepsTheToken()
    {
        Artist artist = await SeedArtist("tiktok-artist-" + Guid.NewGuid().ToString("N")[..6]);

        await using AppDbContext db = fixture.CreateDbContext();
        await CreateSut(db).Handle(
            new ExchangeSocialOAuthCodeCommand(SocialLinkSubjectType.Artist, artist.Id, SocialPlatform.TikTok, "auth-code"),
            default);

        await using AppDbContext verify = fixture.CreateDbContext();
        SocialAccountLink link = verify.SocialAccountLinks.Single(s => s.SubjectId == artist.Id);
        link.SubjectType.Should().Be(SocialLinkSubjectType.Artist);
        link.Platform.Should().Be(SocialPlatform.TikTok);
        link.Handle.Should().Be("stub-username");
        link.IsVerified.Should().BeTrue();
        link.VerificationMethod.Should().Be(SocialVerificationMethod.OAuthConnect);
        // Artist-subject OAuth links keep the token (re-verification job cadence).
        link.EncryptedToken.Should().NotBeNull();
    }

    [Fact]
    public async Task ExchangeSocialOAuthCode_ActiveArtist_WritesAnArtistAuditEntryWithThePlatformOnly()
    {
        Artist artist = await SeedArtist("audit-artist-" + Guid.NewGuid().ToString("N")[..6]);

        await using AppDbContext db = fixture.CreateDbContext();
        await CreateSut(db).Handle(
            new ExchangeSocialOAuthCodeCommand(SocialLinkSubjectType.Artist, artist.Id, SocialPlatform.TikTok, "auth-code"),
            default);

        await using AppDbContext verify = fixture.CreateDbContext();
        AuditLogEntry entry = verify.AuditLogEntries.Single(a => a.TargetId == artist.Id);
        entry.Action.Should().Be(AuditActions.SocialConnectedViaOAuth);
        entry.TargetType.Should().Be(AuditTargetTypes.Artist);
        entry.ActorRole.Should().Be("oauth-callback");
        // MySQL's JSON column re-serialises with spaces, so compare structure, not text. The
        // provider stub's username ("stub-username") must never reach the audit log.
        using JsonDocument metadata = JsonDocument.Parse(entry.Metadata);
        metadata.RootElement.EnumerateObject().Select(p => (p.Name, p.Value.GetString()))
            .Should().Equal(("platform", "TikTok"));
        entry.Metadata.Should().NotContain("stub-username");
    }

    [Theory]
    [InlineData(false, false)] // inactive
    [InlineData(true, true)]   // soft-deleted
    public async Task ExchangeSocialOAuthCode_InactiveOrDeletedArtist_ThrowsAndWritesNothing(bool isActive, bool deleted)
    {
        Artist artist = await SeedArtist("refused-artist-" + Guid.NewGuid().ToString("N")[..6], isActive, deleted);

        await using AppDbContext db = fixture.CreateDbContext();
        Func<Task> act = () => CreateSut(db).Handle(
            new ExchangeSocialOAuthCodeCommand(SocialLinkSubjectType.Artist, artist.Id, SocialPlatform.TikTok, "auth-code"),
            default);

        await act.Should().ThrowAsync<NotFoundException>();

        await using AppDbContext verify = fixture.CreateDbContext();
        verify.SocialAccountLinks.Where(s => s.SubjectId == artist.Id).Should().BeEmpty();
    }

    private static ExchangeSocialOAuthCodeHandler CreateSut(AppDbContext db) =>
        new(db, new StubSocialOAuthProviderFactory(), new StubTokenEncryptor(),
            NullLogger<ExchangeSocialOAuthCodeHandler>.Instance);

    private async Task<Artist> SeedArtist(string slug, bool isActive = true, bool deleted = false)
    {
        await using AppDbContext seed = fixture.CreateDbContext();
        Artist artist = new()
        {
            FirstName = "Test",
            LastName = "Artist",
            Email = $"{slug}@test.com",
            IsActive = isActive,
            DeletedAt = deleted ? DateTime.UtcNow : null,
        };
        artist.SetSlug(slug);
        seed.Artists.Add(artist);
        await seed.SaveChangesAsync();
        return artist;
    }

    private sealed class StubSocialOAuthProviderFactory : ISocialOAuthProviderFactory
    {
        public ISocialOAuthProvider GetProvider(SocialPlatform platform) => new StubSocialOAuthProvider(platform);
    }

    private sealed class StubSocialOAuthProvider(SocialPlatform platform) : ISocialOAuthProvider
    {
        public SocialPlatform Platform => platform;
        public bool IsConfigured => true;
        public string BuildAuthorizationUrl(string state) => $"https://example.com/authorize?state={state}";

        public Task<SocialOAuthTokenResponse> ExchangeCodeAsync(string code, CancellationToken ct) =>
            Task.FromResult(new SocialOAuthTokenResponse("stub-access-token", "stub-external-id", DateTime.UtcNow.AddDays(60)));

        public Task<string> GetUsernameAsync(string accessToken, CancellationToken ct) =>
            Task.FromResult("stub-username");
    }

    private sealed class StubTokenEncryptor : ITokenEncryptor
    {
        public string Encrypt(string plainText) => $"encrypted:{plainText}";
        public string Decrypt(string cipherText) => cipherText.Replace("encrypted:", "");
    }
}
