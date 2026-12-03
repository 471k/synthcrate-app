using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using SynthCrate.Application.Notifications;
using Xunit;

namespace SynthCrate.UnitTests.Notifications;

/// <summary>D32 (EP2): email preview link tokens: signature, lifetime, clock skew, binding and malformed input.</summary>
public class NotificationPreviewTokensTests
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);
    private static readonly DateTime Now = new(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);

    private static NotificationPreviewTokenClaims Claims(DateTime? issuedAt = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), issuedAt ?? Now, Guid.NewGuid());

    [Fact]
    public void Verify_ReturnsTheClaims_OfAFreshToken()
    {
        NotificationPreviewTokenClaims claims = Claims();

        NotificationPreviewTokens.Verify(NotificationPreviewTokens.Issue(claims, Key), Key, Now).Should().Be(claims);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(60, true)]
    [InlineData(61, false)]
    [InlineData(3600, false)]
    public void Verify_Accepts60Seconds_AndNoMore(int secondsLater, bool valid)
    {
        string token = NotificationPreviewTokens.Issue(Claims(), Key);

        (NotificationPreviewTokens.Verify(token, Key, Now.AddSeconds(secondsLater)) is not null).Should().Be(valid);
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void Verify_BoundsHowFarInTheFutureTheIssueTimeMayBe(int secondsAhead, bool valid)
    {
        string token = NotificationPreviewTokens.Issue(Claims(Now.AddSeconds(secondsAhead)), Key);

        (NotificationPreviewTokens.Verify(token, Key, Now) is not null).Should().Be(valid);
    }

    [Fact]
    public void Verify_RefusesAnotherKey()
    {
        string token = NotificationPreviewTokens.Issue(Claims(), Key);

        NotificationPreviewTokens.Verify(token, RandomNumberGenerator.GetBytes(32), Now).Should().BeNull();
    }

    [Fact]
    public void Verify_RefusesAChangedPayload_EvenWhenWellFormed()
    {
        NotificationPreviewTokenClaims claims = Claims();
        string token = NotificationPreviewTokens.Issue(claims, Key);
        string signature = token.Split('.')[1];
        string otherPayload = NotificationPreviewTokens.Issue(claims with { NotificationId = Guid.NewGuid() }, Key).Split('.')[0];

        NotificationPreviewTokens.Verify($"{otherPayload}.{signature}", Key, Now).Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("a.b.c")]
    [InlineData("!!!.???")]
    [InlineData(".")]
    public void Verify_RefusesMalformedInput(string? token)
    {
        NotificationPreviewTokens.Verify(token, Key, Now).Should().BeNull();
    }

    [Fact]
    public void Verify_RefusesASignedPayloadWithTheWrongShape()
    {
        byte[] payload = Encoding.UTF8.GetBytes("not|four|fields");
        string token = $"{B64(payload)}.{B64(HMACSHA256.HashData(Key, payload))}";

        NotificationPreviewTokens.Verify(token, Key, Now).Should().BeNull();
    }

    [Fact]
    public void Verify_RefusesAnOverlongToken()
    {
        NotificationPreviewTokens.Verify(new string('a', 600) + "." + new string('b', 10), Key, Now).Should().BeNull();
    }

    [Fact]
    public void Tokens_AreUrlSafe()
    {
        string token = NotificationPreviewTokens.Issue(Claims(), Key);

        token.Should().MatchRegex("^[A-Za-z0-9_-]+\\.[A-Za-z0-9_-]+$");
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(" ", false)]
    [InlineData("c2hvcnQta2V5", false)]
    [InlineData("not base64!", false)]
    public void KeyBytes_IsNull_ForAMissingShortOrMalformedKey(string? key, bool expected)
    {
        (new NotificationPreviewOptions { LinkKey = key }.KeyBytes() is not null).Should().Be(expected);
    }

    [Fact]
    public void KeyBytes_DecodesA32ByteKey()
    {
        new NotificationPreviewOptions { LinkKey = Convert.ToBase64String(Key) }.KeyBytes().Should().Equal(Key);
    }

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
