using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.API.Extensions;
using SynthCrate.API.Middleware;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests.Social;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

// The ownership matrix, end to end (P2.5): the REAL authorization pipeline, real MySQL and real JWTs with
// distinct user ids, and no tenant claim (SynthCrate issues none). Unit tests can't prove the policy layer.
//
// Two creators. For each artist-scoped connect/verify/disconnect operation: a creator succeeds on their own
// profile and gets 404 on the other creator's (never 403, so ids can't be probed); a label manager gets 404 unless
// they own the artist; the admin succeeds on any; a listener is rejected by policy (403); no token is 401. The
// template's studio isolation (403 for a colleague, owner access to every artist in the studio) went with tenancy.
[Collection("Database")]
public class ArtistSocialEndpointAuthorizationTests(DatabaseFixture fixture)
{
    private const string SigningKeyValue = "artist-social-endpoint-test-key-32-bytes-min!";

    public static IEnumerable<object[]> Operations() =>
    [
        ["GET",    "social/tiktok/connect-url", HttpStatusCode.OK],
        ["PUT",    "social/tiktok/handle",      HttpStatusCode.NoContent],
        ["POST",   "social/tiktok/request-code", HttpStatusCode.OK],
        ["POST",   "social/tiktok/verify-code", HttpStatusCode.OK],
        ["DELETE", "social/tiktok/disconnect",  HttpStatusCode.NoContent],
    ];

    private sealed record World(Artist A1, Artist A2);

    private async Task<World> SeedWorld()
    {
        Artist Make(string name) => new()
        {
            UserId = Guid.NewGuid(),
            FirstName = name,
            LastName = "Tester",
            Email = $"{Guid.NewGuid():N}@social.test",
        };

        Artist a1 = Make("A1");
        Artist a2 = Make("A2");

        // Each artist has a TikTok link with a handle and a live pending code, so every one of the
        // seven operations has something to succeed against.
        await using AppDbContext db = fixture.CreateDbContext();
        db.Artists.AddRange(a1, a2);
        foreach (Artist artist in new[] { a1, a2 })
        {
            db.SocialAccountLinks.Add(new SocialAccountLink
            {
                SubjectType = SocialLinkSubjectType.Artist,
                SubjectId = artist.Id,
                Platform = SocialPlatform.TikTok,
                Handle = "seeded",
                PendingVerificationCode = "SYNTH-ABC123",
                PendingCodeExpiresAt = DateTime.UtcNow.AddHours(1),
            });
        }
        await db.SaveChangesAsync();

        return new World(a1, a2);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Artist_OnOwnProfile_Succeeds(string method, string path, HttpStatusCode expected)
    {
        World w = await SeedWorld();
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await Send(client, method, w.A1.Id, path,
            Token("creator", w.A1.UserId!.Value));

        response.StatusCode.Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Creator_OnAnotherCreator_Returns404(string method, string path, HttpStatusCode _)
    {
        World w = await SeedWorld();
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await Send(client, method, w.A2.Id, path,
            Token("creator", w.A1.UserId!.Value));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task LabelManager_OnSomeoneElsesArtist_Returns404(string method, string path, HttpStatusCode _)
    {
        World w = await SeedWorld();
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();
        string labelManager = Token("label_manager", Guid.NewGuid());

        (await Send(client, method, w.A1.Id, path, labelManager)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(client, method, w.A2.Id, path, labelManager)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Admin_OnAnyArtist_Succeeds(string method, string path, HttpStatusCode expected)
    {
        World w = await SeedWorld();
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await Send(client, method, w.A2.Id, path, Token("admin", Guid.NewGuid()));

        response.StatusCode.Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task LabelManagerWhoOwnsAnArtist_ActsOnTheirOwnOnly(
        string method, string path, HttpStatusCode expected)
    {
        World w = await SeedWorld();
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        // The token's user id IS artist A1's linked user with the "label_manager" role: ownership is by user id,
        // so A1 succeeds and A2 is 404. The template gave this dual-role account access to every artist in the studio.
        string token = Token("label_manager", w.A1.UserId!.Value);

        (await Send(client, method, w.A2.Id, path, token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Send(client, method, w.A1.Id, path, token)).StatusCode.Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Listener_IsRejected(string method, string path, HttpStatusCode _)
    {
        World w = await SeedWorld();
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await Send(client, method, w.A1.Id, path,
            Token("listener", Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task NoToken_Returns401(string method, string path, HttpStatusCode _)
    {
        World w = await SeedWorld();
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await Send(client, method, w.A1.Id, path, token: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Creator_FailedAttemptOnAnotherCreator_ChangesNothingAndWritesNoAuditEntry()
    {
        World w = await SeedWorld();
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await Send(client, "PUT", w.A2.Id, "social/tiktok/handle",
            Token("creator", w.A1.UserId!.Value));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await using AppDbContext verify = fixture.CreateDbContext();
        verify.SocialAccountLinks.Single(l => l.SubjectId == w.A2.Id).Handle.Should().Be("seeded");
        verify.AuditLogEntries.Any(a => a.TargetId == w.A2.Id).Should().BeFalse();
    }

    [Fact]
    public async Task Artist_SuccessfulHandleUpdateOnOwnProfile_WritesAnAuditEntryWithoutTheHandle()
    {
        World w = await SeedWorld();
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await Send(client, "PUT", w.A1.Id, "social/tiktok/handle",
            Token("creator", w.A1.UserId!.Value));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await using AppDbContext verify = fixture.CreateDbContext();
        AuditLogEntry entry = verify.AuditLogEntries.Single(a => a.TargetId == w.A1.Id);
        entry.Action.Should().Be(AuditActions.SocialHandleUpdated);
        entry.ActorRole.Should().Be("creator");
        entry.ActorUserId.Should().Be(w.A1.UserId!.Value);
        // MySQL's JSON column re-serialises with spaces, so compare structure, not text.
        using JsonDocument metadata = JsonDocument.Parse(entry.Metadata);
        metadata.RootElement.EnumerateObject().Select(p => (p.Name, p.Value.GetString()))
            .Should().Equal(("platform", "TikTok"));
        entry.Metadata.Should().NotContain("changed-handle");
    }

    private static HttpRequestMessage BuildRequest(string method, string url, string? token)
    {
        HttpRequestMessage request = new(new HttpMethod(method), url);
        if (method == "PUT") request.Content = JsonContent.Create(new UpdateSocialHandleRequest("changed-handle"));
        if (token is not null) request.Headers.Add("Authorization", $"Bearer {token}");
        return request;
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, string method, Guid artistId, string path, string? token) =>
        client.SendAsync(BuildRequest(method, $"/api/v1/artists/{artistId}/{path}", token));

    private async Task<IHost> BuildHost()
    {
        ISubscriptionAccessService subscriptions = Substitute.For<ISubscriptionAccessService>();
        subscriptions.IsStudioActiveAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        subscriptions.GetSnapshotAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new SubscriptionSnapshot(SubscriptionStatus.Active, null, DateTime.MinValue));
        IPlanLimitService planLimits = Substitute.For<IPlanLimitService>();

        // The third-party edges: configured providers and a bio checker that always finds the code,
        // so the only thing that can make a request fail is authorization/tenancy.
        ISocialOAuthProvider provider = Substitute.For<ISocialOAuthProvider>();
        provider.IsConfigured.Returns(true);
        provider.BuildAuthorizationUrl(Arg.Any<string>()).Returns("https://social.test/authorize");
        ISocialOAuthProviderFactory providerFactory = Substitute.For<ISocialOAuthProviderFactory>();
        providerFactory.GetProvider(Arg.Any<SocialPlatform>()).Returns(provider);
        ISocialOAuthStateSigner socialSigner = Substitute.For<ISocialOAuthStateSigner>();
        socialSigner.Sign(Arg.Any<SocialLinkSubjectType>(), Arg.Any<Guid>(), Arg.Any<SocialPlatform>())
            .Returns("signed-social-state");
        ISocialBioChecker checker = Substitute.For<ISocialBioChecker>();
        checker.IsSupported.Returns(true);
        checker.BioContainsCodeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        ISocialBioCheckerFactory checkerFactory = Substitute.For<ISocialBioCheckerFactory>();
        checkerFactory.GetChecker(Arg.Any<SocialPlatform>()).Returns(checker);

        // Same reasoning as ClientArtistEndpointAuthorizationTests: AddMediatR registers every
        // handler in the Application assembly, most needing infrastructure this narrow host
        // doesn't provide, so validate-on-build is off.
        IHostBuilder builder = new HostBuilder()
            .UseDefaultServiceProvider(options =>
            {
                options.ValidateOnBuild = false;
                options.ValidateScopes = false;
            })
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddLogging();
                    services.AddRouting();
                    services.AddHttpContextAccessor();
                    services.AddScoped<ICurrentUser, CurrentUserService>();
                    services.AddSingleton(subscriptions);
                    services.AddSingleton(planLimits);
                    services.AddSingleton(providerFactory);
                    services.AddSingleton(socialSigner);
                    services.AddSingleton(checkerFactory);

                    services.AddDbContext<AppDbContext>(options =>
                        options.UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql));
                    services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

                    Assembly applicationAssembly = typeof(ValidationBehavior<,>).Assembly;
                    services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(applicationAssembly));
                    services.AddValidatorsFromAssembly(applicationAssembly);
                    services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
                    services.AddTransient(typeof(IPipelineBehavior<,>), typeof(PlanLimitBehavior<,>));
                    services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));

                    services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                        .AddJwtBearer(o =>
                        {
                            o.TokenValidationParameters = new TokenValidationParameters
                            {
                                ValidIssuer = "iss",
                                ValidAudience = "aud",
                                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKeyValue)),
                                ClockSkew = TimeSpan.Zero,
                            };
                        });
                    services.AddApiAuthorization();
                });
                webBuilder.Configure(app =>
                {
                    app.UseMiddleware<ExceptionMiddleware>();
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapSocialEndpoints();
                    });
                });
            });

        return await builder.StartAsync();
    }

    private static string Token(string role, Guid userId) =>
        new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: "iss", audience: "aud",
            claims:
            [
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role),
            ],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKeyValue)),
                SecurityAlgorithms.HmacSha256)));
}
