using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.UnitTests.Services;

public class OAuthTokenValidatorTests : IDisposable
{
    private const string GoogleIssuer = "https://accounts.google.com";
    private const string GoogleAudience = "test-google-client-id";
    private const string KeyId = "test-key-1";

    private readonly RSA _rsa = RSA.Create(2048);
    private readonly IHttpClientFactory _http = Substitute.For<IHttpClientFactory>();
    private readonly IDistributedCache _cache = new MemoryDistributedCache(
        Options.Create(new MemoryDistributedCacheOptions()));

    public void Dispose() => _rsa.Dispose();

    private OAuthTokenValidator CreateSut() => new(
        _http,
        _cache,
        Options.Create(new GoogleOptions { ClientId = GoogleAudience }),
        Options.Create(new AppleOptions { ClientId = "test-apple-client-id" }),
        NullLogger<OAuthTokenValidator>.Instance);

    private string BuildJwksJson()
    {
        RSAParameters publicParams = _rsa.ExportParameters(false);
        string n = Base64UrlEncoder.Encode(publicParams.Modulus);
        string e = Base64UrlEncoder.Encode(publicParams.Exponent);
        return $$"""{"keys":[{"kty":"RSA","kid":"{{KeyId}}","use":"sig","alg":"RS256","n":"{{n}}","e":"{{e}}"}]}""";
    }

    private string BuildSignedGoogleToken(string email = "user@example.com", string sub = "sub-123", params Claim[] more) =>
        BuildSignedToken(GoogleIssuer, GoogleAudience, email, sub, more);

    private string BuildSignedToken(string issuer, string audience, string email, string sub, params Claim[] more)
    {
        RsaSecurityKey key = new(_rsa) { KeyId = KeyId };
        SigningCredentials creds = new(key, SecurityAlgorithms.RsaSha256);

        JwtSecurityToken token = new(
            issuer: issuer,
            audience: audience,
            claims: [new Claim("email", email), new Claim("sub", sub), .. more],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>The token's payload as the provider wrote it, to prove a test really sent a JSON boolean or a string.</summary>
    private static string PayloadJson(string idToken) => Base64UrlEncoder.Decode(idToken.Split('.')[1]);

    private void MockHttpReturnsJwks()
    {
        string jwksJson = BuildJwksJson();
        FakeHttpMessageHandler handler = new(jwksJson);
        _http.CreateClient("OAuthJwks").Returns(new HttpClient(handler));
    }

    [Fact]
    public async Task ValidateGoogleTokenAsync_CacheMiss_FetchesFromHttpAndCaches()
    {
        MockHttpReturnsJwks();
        string idToken = BuildSignedGoogleToken();

        OAuthUserInfo result = await CreateSut().ValidateGoogleTokenAsync(idToken, default);

        result.Email.Should().Be("user@example.com");
        result.ProviderUserId.Should().Be("sub-123");
        (await _cache.GetAsync("jwks_google")).Should().NotBeNull();
    }

    [Fact]
    public async Task ValidateGoogleTokenAsync_SecondCall_HitsCacheNotHttp()
    {
        MockHttpReturnsJwks();
        string idToken = BuildSignedGoogleToken();
        OAuthTokenValidator sut = CreateSut();

        await sut.ValidateGoogleTokenAsync(idToken, default);
        await sut.ValidateGoogleTokenAsync(idToken, default);

        _http.Received(1).CreateClient("OAuthJwks");
    }

    [Fact]
    public async Task ValidateGoogleTokenAsync_CacheUnavailable_FallsBackToHttpInsteadOfThrowing()
    {
        MockHttpReturnsJwks();
        string idToken = BuildSignedGoogleToken();

        IDistributedCache brokenCache = Substitute.For<IDistributedCache>();
        brokenCache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("Redis unavailable"));

        OAuthTokenValidator sut = new(
            _http,
            brokenCache,
            Options.Create(new GoogleOptions { ClientId = GoogleAudience }),
            Options.Create(new AppleOptions { ClientId = "test-apple-client-id" }),
            NullLogger<OAuthTokenValidator>.Instance);

        OAuthUserInfo result = await sut.ValidateGoogleTokenAsync(idToken, default);

        result.Email.Should().Be("user@example.com");
    }

    [Fact]
    public async Task ValidateGoogleTokenAsync_TokenSignedWithWrongKey_ThrowsInvalidOperationException()
    {
        MockHttpReturnsJwks();

        using RSA otherRsa = RSA.Create(2048);
        RsaSecurityKey otherKey = new(otherRsa) { KeyId = KeyId };
        SigningCredentials badCreds = new(otherKey, SecurityAlgorithms.RsaSha256);
        JwtSecurityToken badToken = new(
            issuer: GoogleIssuer, audience: GoogleAudience,
            claims: [new Claim("email", "user@example.com"), new Claim("sub", "sub-123")],
            expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: badCreds);
        string idToken = new JwtSecurityTokenHandler().WriteToken(badToken);

        Func<Task> act = () => CreateSut().ValidateGoogleTokenAsync(idToken, default);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    // ── D51 (AS1, AS3): email_verified, iat and nonce ───────────────────────────

    [Fact]
    public async Task ValidateGoogleTokenAsync_EmailVerifiedAsAJsonBoolean_IsVerified()
    {
        MockHttpReturnsJwks();
        string idToken = BuildSignedGoogleToken(more: new Claim("email_verified", "true", ClaimValueTypes.Boolean));
        PayloadJson(idToken).Should().Contain("\"email_verified\":true");

        OAuthUserInfo result = await CreateSut().ValidateGoogleTokenAsync(idToken, default);

        result.EmailVerified.Should().BeTrue();
    }

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    public async Task ValidateAppleTokenAsync_EmailVerifiedAsTheStringTrue_IsVerified(string value)
    {
        MockHttpReturnsJwks();
        string idToken = BuildSignedToken("https://appleid.apple.com", "test-apple-client-id", "user@example.com", "apple-sub",
            new Claim("email_verified", value));
        PayloadJson(idToken).Should().Contain($"\"email_verified\":\"{value}\"");

        OAuthUserInfo result = await CreateSut().ValidateAppleTokenAsync(idToken, default);

        result.EmailVerified.Should().BeTrue();
    }

    [Fact]
    public async Task ValidateGoogleTokenAsync_EmailVerifiedFalseAsAJsonBoolean_IsNotVerified()
    {
        MockHttpReturnsJwks();
        string idToken = BuildSignedGoogleToken(more: new Claim("email_verified", "false", ClaimValueTypes.Boolean));
        PayloadJson(idToken).Should().Contain("\"email_verified\":false");

        OAuthUserInfo result = await CreateSut().ValidateGoogleTokenAsync(idToken, default);

        result.EmailVerified.Should().BeFalse();
    }

    [Theory]
    [InlineData("false")]
    [InlineData("1")]
    [InlineData("yes")]
    [InlineData("")]
    public async Task ValidateGoogleTokenAsync_AnyOtherEmailVerifiedValue_IsNotVerified(string value)
    {
        MockHttpReturnsJwks();
        string idToken = BuildSignedGoogleToken(more: new Claim("email_verified", value));

        OAuthUserInfo result = await CreateSut().ValidateGoogleTokenAsync(idToken, default);

        result.EmailVerified.Should().BeFalse();
    }

    [Fact]
    public async Task ValidateGoogleTokenAsync_WithoutEmailVerifiedIatOrNonce_IsNotVerified_AndCarriesNeither()
    {
        MockHttpReturnsJwks();
        string idToken = BuildSignedGoogleToken();

        OAuthUserInfo result = await CreateSut().ValidateGoogleTokenAsync(idToken, default);

        result.EmailVerified.Should().BeFalse();
        result.IssuedAt.Should().BeNull();
        result.Nonce.Should().BeNull();
    }

    [Fact]
    public async Task ValidateGoogleTokenAsync_ReadsIatAsUtc_AndTheNonce()
    {
        MockHttpReturnsJwks();
        DateTimeOffset issuedAt = DateTimeOffset.UtcNow.AddSeconds(-42);
        string idToken = BuildSignedGoogleToken(more:
        [
            new Claim("iat", issuedAt.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture), ClaimValueTypes.Integer64),
            new Claim("nonce", "nonce-from-the-request"),
        ]);

        OAuthUserInfo result = await CreateSut().ValidateGoogleTokenAsync(idToken, default);

        result.IssuedAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(issuedAt.ToUnixTimeSeconds()).UtcDateTime);
        result.IssuedAt!.Value.Kind.Should().Be(DateTimeKind.Utc);
        result.Nonce.Should().Be("nonce-from-the-request");
    }

    [Theory]
    [InlineData("-5")]
    [InlineData("99999999999999999")]
    public async Task ValidateGoogleTokenAsync_AnIatOutOfRange_IsTreatedAsMissing(string iat)
    {
        MockHttpReturnsJwks();
        string idToken = BuildSignedGoogleToken(more: new Claim("iat", iat));

        OAuthUserInfo result = await CreateSut().ValidateGoogleTokenAsync(idToken, default);

        result.IssuedAt.Should().BeNull();
    }

    [Fact]
    public async Task ValidateGoogleTokenAsync_AnIatThatIsNotANumber_MakesTheTokenInvalid()
    {
        // The JWT reader itself refuses a token whose iat isn't numeric: stricter than "no issue time".
        MockHttpReturnsJwks();
        string idToken = BuildSignedGoogleToken(more: new Claim("iat", "not-a-number"));

        Func<Task> act = () => CreateSut().ValidateGoogleTokenAsync(idToken, default);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Invalid Google ID token.");
    }

    private sealed class FakeHttpMessageHandler(string responseBody) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
            });
    }
}
