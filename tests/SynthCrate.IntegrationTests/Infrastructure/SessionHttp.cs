using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>D68: signing in, renewing and checking a session over HTTP, as the web client does.</summary>
public static class SessionHttp
{
    public const string LoginUrl = "/api/v1/auth/login";
    public const string RefreshUrl = "/api/v1/auth/refresh";
    public const string MeUrl = "/api/v1/account/me";

    public static async Task<AuthResponse> SignInAsync(HttpClient client, string email, string password = AccountApiHost.Password)
    {
        using HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, LoginUrl, null, new LoginRequest(email, password));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    /// <summary>A renewal. A refusal must be the 422 the web client reads as "signed out" (baseQuery.ts).</summary>
    public static async Task<(HttpStatusCode Status, AuthResponse? Tokens)> RenewAsync(HttpClient client, string refreshToken)
    {
        using HttpResponseMessage response = await ApiTestHost.SendAsync(
            client, HttpMethod.Post, RefreshUrl, null, new RefreshTokenRequest(refreshToken));
        if (response.StatusCode == HttpStatusCode.OK) return (response.StatusCode, await response.Content.ReadFromJsonAsync<AuthResponse>());

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be("Invalid refresh token.");
        return (response.StatusCode, null);
    }

    /// <summary>What the account page's request answers with this access token: 200 while its session is open, else 401.</summary>
    public static async Task<HttpStatusCode> StatusOfMeAsync(HttpClient client, string accessToken)
    {
        using HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, MeUrl, accessToken);
        return response.StatusCode;
    }

    public static Guid SessionIdOf(AuthResponse tokens) => Guid.Parse(tokens.RefreshToken.Split('.')[0]);

    /// <summary>Neither of the session's tokens works any more.</summary>
    public static async Task ShouldBeOverAsync(HttpClient client, AuthResponse tokens)
    {
        (await StatusOfMeAsync(client, tokens.AccessToken)).Should().Be(HttpStatusCode.Unauthorized);
        (await RenewAsync(client, tokens.RefreshToken)).Status.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>Both of the session's tokens still work.</summary>
    public static async Task ShouldBeOpenAsync(HttpClient client, AuthResponse tokens)
    {
        (await StatusOfMeAsync(client, tokens.AccessToken)).Should().Be(HttpStatusCode.OK);
        (await RenewAsync(client, tokens.RefreshToken)).Status.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>The token of a password reset link, as the emailed link carries it.</summary>
    public static async Task<string> ResetTokenAsync(IHost host, string email)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        IIdentityService identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        return (await identity.GeneratePasswordResetTokenAsync(email)).Token!;
    }
}
