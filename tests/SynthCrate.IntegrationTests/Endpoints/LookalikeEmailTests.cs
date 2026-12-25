using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Interfaces;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D68: MySQL compares addresses without accents, width or invisible characters, so a query for an address that only looks
/// like an account's finds that account. Whoever owns the look-alike address must not get its reset link, sign in to it
/// with Google, or have tries on its password counted somewhere else.
/// </summary>
[Collection("Database")]
public class LookalikeEmailTests(DatabaseFixture fixture)
{
    private readonly FakeOAuthTokenValidator _validator = new();

    private Task<IHost> StartAsync() => AccountApiHost.StartAsync(fixture, e => e.MapAuthEndpoints(), _validator);

    /// <summary>An account's address, and one that looks like it: an accent, an invisible character, a full-width letter.</summary>
    private static (string Real, string Lookalike) Addresses(string letter)
    {
        string id = Guid.NewGuid().ToString("N");
        return ($"lena-{id}@example.com", $"l{letter}na-{id}@example.com");
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path, object body) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/auth/{path}", null, body);

    [Theory]
    [InlineData("\u00e9")]
    [InlineData("e\u200b")]
    [InlineData("\uff45")]
    public async Task AnAddressThatOnlyLooksLikeAnAccounts_OpensNothing(string letter)
    {
        (string real, string lookalike) = Addresses(letter);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, real);
        CapturingNotificationService mail = host.Services.GetRequiredService<CapturingNotificationService>();

        // The reset link of the account would go to the other address.
        await PostAsync(client, "forgot-password", new ForgotPasswordRequest(lookalike));
        mail.Emails.Should().BeEmpty();

        // The right password, with the wrong address.
        using HttpResponseMessage signIn = await PostAsync(client, "login", new LoginRequest(lookalike, AccountApiHost.Password));
        signIn.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // Google says that the other address is this person's. That says nothing about the account's address.
        string token = _validator.TokenFor(new OAuthUserInfo(lookalike, $"sub-{Guid.NewGuid():N}", "Lena", true, DateTime.UtcNow, null));
        using HttpResponseMessage google = await PostAsync(client, "oauth/login", new OAuthLoginRequest("google", token));
        google.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(google)).Should().Be(OAuthLoginHandler.NoAccountMessage);
        (await AccountApiHost.LoginsAsync(host, userId)).Should().BeEmpty();
    }

    [Fact]
    public async Task ALookalikeAddress_CantHaveAnAccountOfItsOwn_AndCaseStillDoesntMatter()
    {
        (string real, string lookalike) = Addresses("\u00e9");
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        await AccountApiHost.CreatePasswordAccountAsync(host, real);
        CapturingNotificationService mail = host.Services.GetRequiredService<CapturingNotificationService>();

        using HttpResponseMessage signUp = await PostAsync(client, "register",
            new RegisterUserRequest(lookalike, AccountApiHost.Password, "listener", "Lena"));
        signUp.IsSuccessStatusCode.Should().BeFalse();

        string upper = real.ToUpperInvariant();
        using HttpResponseMessage signIn = await PostAsync(client, "login", new LoginRequest(upper, AccountApiHost.Password));
        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
        await PostAsync(client, "forgot-password", new ForgotPasswordRequest(upper));
        mail.Emails.Should().ContainSingle();
    }
}
