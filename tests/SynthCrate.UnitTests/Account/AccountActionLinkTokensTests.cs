using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using SynthCrate.Application.Account;
using SynthCrate.Application.Notifications;

namespace SynthCrate.UnitTests.Account;

/// <summary>D51 (AS4): account-action link tokens: signature, the 30-minute lifetime, clock skew, binding and malformed input.</summary>
public class AccountActionLinkTokensTests
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private static AccountActionLinkClaims Claims(string action = AccountActions.DeleteAccount, DateTime? issuedAt = null) =>
        new(Guid.NewGuid(), action, issuedAt ?? Now, Guid.NewGuid());

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>A token whose signature is genuine (signed with <see cref="Key"/>) over a payload the test chose.</summary>
    private static string Signed(string payload)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(payload);
        return $"{Base64Url(bytes)}.{Base64Url(HMACSHA256.HashData(Key, bytes))}";
    }

    [Theory]
    [InlineData(AccountActions.DeleteAccount)]
    [InlineData(AccountActions.ChangeEmail)]
    [InlineData(AccountActions.SetPassword)]
    public void Verify_ReturnsTheClaims_OfAFreshToken(string action)
    {
        AccountActionLinkClaims claims = Claims(action);

        AccountActionLinkTokens.Verify(AccountActionLinkTokens.Issue(claims, Key), Key, Now).Should().Be(claims);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(29 * 60, true)]
    [InlineData(30 * 60, true)]
    [InlineData(30 * 60 + 1, false)]
    [InlineData(24 * 3600, false)]
    public void Verify_Accepts30Minutes_AndNoMore(int secondsLater, bool valid)
    {
        string token = AccountActionLinkTokens.Issue(Claims(), Key);

        (AccountActionLinkTokens.Verify(token, Key, Now.AddSeconds(secondsLater)) is not null).Should().Be(valid);
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void Verify_BoundsHowFarInTheFutureTheIssueTimeMayBe(int secondsAhead, bool valid)
    {
        string token = AccountActionLinkTokens.Issue(Claims(issuedAt: Now.AddSeconds(secondsAhead)), Key);

        (AccountActionLinkTokens.Verify(token, Key, Now) is not null).Should().Be(valid);
    }

    [Fact]
    public void Verify_RefusesAnotherKey()
    {
        string token = AccountActionLinkTokens.Issue(Claims(), Key);

        AccountActionLinkTokens.Verify(token, RandomNumberGenerator.GetBytes(32), Now).Should().BeNull();
    }

    [Fact]
    public void Verify_RefusesAChangedPayload_EvenWhenWellFormed()
    {
        AccountActionLinkClaims claims = Claims();
        string token = AccountActionLinkTokens.Issue(claims, Key);
        string signature = token.Split('.')[1];
        // The same link, re-pointed at another user or another action, with the original signature.
        string otherUser = AccountActionLinkTokens.Issue(claims with { UserId = Guid.NewGuid() }, Key).Split('.')[0];
        string otherAction = AccountActionLinkTokens.Issue(claims with { Action = AccountActions.SetPassword }, Key).Split('.')[0];

        AccountActionLinkTokens.Verify($"{otherUser}.{signature}", Key, Now).Should().BeNull();
        AccountActionLinkTokens.Verify($"{otherAction}.{signature}", Key, Now).Should().BeNull();
    }

    [Fact]
    public void Verify_RefusesAChangedSignature()
    {
        string token = AccountActionLinkTokens.Issue(Claims(), Key);
        string[] parts = token.Split('.');
        string flipped = (parts[1][0] == 'A' ? 'B' : 'A') + parts[1][1..];

        AccountActionLinkTokens.Verify($"{parts[0]}.{flipped}", Key, Now).Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("a.b.c")]
    [InlineData("!!!.???")]
    [InlineData(".")]
    public void Verify_RefusesMalformedInput(string? token) =>
        AccountActionLinkTokens.Verify(token, Key, Now).Should().BeNull();

    [Fact]
    public void Verify_RefusesAnOverlongToken() =>
        AccountActionLinkTokens.Verify(new string('A', 513), Key, Now).Should().BeNull();

    [Fact]
    public void Verify_RefusesAGenuinelySignedPayload_OfAnotherShape()
    {
        string user = Guid.NewGuid().ToString("N");
        string id = Guid.NewGuid().ToString("N");
        string ticks = Now.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // An unknown action, a missing field, another purpose, a non-numeric time: each signed with the real key.
        AccountActionLinkTokens.Verify(Signed($"account-action-link-v1|{user}|transfer-account|{ticks}|{id}"), Key, Now).Should().BeNull();
        AccountActionLinkTokens.Verify(Signed($"account-action-link-v1|{user}|delete-account|{ticks}"), Key, Now).Should().BeNull();
        AccountActionLinkTokens.Verify(Signed($"something-else|{user}|delete-account|{ticks}|{id}"), Key, Now).Should().BeNull();
        AccountActionLinkTokens.Verify(Signed($"account-action-link-v1|{user}|delete-account|soon|{id}"), Key, Now).Should().BeNull();
        AccountActionLinkTokens.Verify(Signed($"account-action-link-v1|{user}|delete-account|{ticks}|{id}"), Key, Now).Should().NotBeNull("the control: the right shape verifies");
    }

    [Fact]
    public void AnEmailPreviewLinkToken_NeverVerifiesAsAnAccountActionLink_EvenWithTheSameKey()
    {
        string preview = NotificationPreviewTokens.Issue(new NotificationPreviewTokenClaims(Guid.NewGuid(), Guid.NewGuid(), Now, Guid.NewGuid()), Key);

        AccountActionLinkTokens.Verify(preview, Key, Now).Should().BeNull();
    }

    [Fact]
    public void Issue_RefusesAnUnknownAction()
    {
        Action act = () => AccountActionLinkTokens.Issue(Claims("transfer-account"), Key);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TwoLinksForTheSameUserAndAction_Differ()
    {
        Guid userId = Guid.NewGuid();
        string first = AccountActionLinkTokens.Issue(new AccountActionLinkClaims(userId, AccountActions.DeleteAccount, Now, Guid.NewGuid()), Key);
        string second = AccountActionLinkTokens.Issue(new AccountActionLinkClaims(userId, AccountActions.DeleteAccount, Now, Guid.NewGuid()), Key);

        first.Should().NotBe(second);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("not base64!", false)]
    [InlineData("c2hvcnQta2V5", false)] // "short-key": decodes, but under 32 bytes
    public void Options_KeyBytes_IsNull_ForAMissingOrUnusableKey(string? key, bool usable) =>
        (new AccountActionLinkOptions { Key = key }.KeyBytes() is not null).Should().Be(usable);

    [Fact]
    public void Options_KeyBytes_DecodesA32ByteKey()
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);

        new AccountActionLinkOptions { Key = Convert.ToBase64String(key) }.KeyBytes().Should().Equal(key);
    }
}
