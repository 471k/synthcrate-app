using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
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
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// Extraction P2.5: for every retained write on a user-owned row, and every retained read of a non-public row,
/// another user gets 404 (never 403, so ids can't be probed) and the row is left untouched. Real pipeline, real
/// MySQL, real JWTs with no tenant claim. With the tenant filter gone, these checks are the only thing between one
/// account and another's data.
///
/// The social-link endpoints are covered the same way by ArtistSocialEndpointAuthorizationTests, conduct reports by
/// ConductReportEndpointAuthorizationTests. Reads and writes keyed on the caller's own id from the token (saved
/// images, notifications, onboarding state, help search log, presigned uploads, "my" artist and "my" feedback) can't
/// name another user's row at all; SavedImages_OneUsersUnsave_LeavesAnotherUsersSaveAlone pins that for the one of
/// them that takes a row id.
/// </summary>
[Collection("Database")]
public class OwnershipEndpointTests(DatabaseFixture fixture)
{
    private const string SigningKeyValue = "ownership-endpoint-test-key-at-least-32-bytes!";

    // ── Artist profile ─────────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateArtist_AnotherCreator_Gets404_AndTheProfileIsUnchanged()
    {
        Artist victim = await SeedArtistAsync(Guid.NewGuid(), "Victim");
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Put, $"/api/v1/artists/{victim.Id}",
            BuildToken(Guid.NewGuid(), "creator"),
            new UpdateArtistRequest("Hijacked", "Name", $"{Guid.NewGuid():N}@test.local"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReloadArtistAsync(victim.Id)).FirstName.Should().Be("Victim");
    }

    [Fact]
    public async Task UpdateArtist_LabelManagerWhoDoesNotOwnIt_Gets404()
    {
        Artist victim = await SeedArtistAsync(Guid.NewGuid(), "Victim");
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Put, $"/api/v1/artists/{victim.Id}",
            BuildToken(Guid.NewGuid(), "label_manager"),
            new UpdateArtistRequest("Hijacked", "Name", $"{Guid.NewGuid():N}@test.local"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateArtist_Owner_Succeeds()
    {
        Guid userId = Guid.NewGuid();
        Artist own = await SeedArtistAsync(userId, "Owner");
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Put, $"/api/v1/artists/{own.Id}",
            BuildToken(userId, "creator"), new UpdateArtistRequest("Renamed", "Owner", $"{Guid.NewGuid():N}@test.local"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReloadArtistAsync(own.Id)).FirstName.Should().Be("Renamed");
    }

    [Fact]
    public async Task UpdatePortfolio_AnotherCreator_Gets404_AndThePortfolioIsUnchanged()
    {
        Artist victim = await SeedArtistAsync(Guid.NewGuid(), "Victim", portfolioUrl: "https://img.test/original.jpg");
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Put, $"/api/v1/artists/{victim.Id}/portfolio-images",
            BuildToken(Guid.NewGuid(), "creator"),
            new UpdateArtistPortfolioRequest([new PortfolioImageInput("https://img.test/injected.jpg", null, null)]));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await using AppDbContext db = fixture.CreateDbContext();
        List<string> urls = await db.PortfolioImages.Where(p => p.ArtistId == victim.Id).Select(p => p.ImageUrl).ToListAsync();
        urls.Should().Equal("https://img.test/original.jpg");
    }

    // ── Review responses ───────────────────────────────────────────────────────

    [Fact]
    public async Task RespondToReview_AnotherCreator_Gets404_AndNoResponseIsStored()
    {
        Artist reviewed = await SeedArtistAsync(Guid.NewGuid(), "Reviewed");
        Guid reviewId = await SeedArtistReviewAsync(reviewed.Id);
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, $"/api/v1/reviews/{reviewId}/respond",
            BuildToken(Guid.NewGuid(), "creator"), new RespondToReviewRequest("Not mine to answer"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Reviews.SingleAsync(r => r.Id == reviewId)).OwnerResponse.Should().BeNull();
    }

    [Fact]
    public async Task RespondToReview_TheReviewedCreator_Succeeds()
    {
        Guid userId = Guid.NewGuid();
        Artist reviewed = await SeedArtistAsync(userId, "Reviewed");
        Guid reviewId = await SeedArtistReviewAsync(reviewed.Id);
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, $"/api/v1/reviews/{reviewId}/respond",
            BuildToken(userId, "creator"), new RespondToReviewRequest("Thank you"));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // ── Feedback threads ───────────────────────────────────────────────────────

    [Fact]
    public async Task FeedbackMessages_AnotherUsersTicket_ReadGets404()
    {
        Guid reportId = await SeedFeedbackAsync(Guid.NewGuid());
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/v1/feedback/{reportId}/messages",
            BuildToken(Guid.NewGuid(), "listener"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task FeedbackMessages_AnotherUsersTicket_PostGets404_AndNothingIsStored()
    {
        Guid reportId = await SeedFeedbackAsync(Guid.NewGuid());
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Post, $"/api/v1/feedback/{reportId}/messages",
            BuildToken(Guid.NewGuid(), "creator"), new PostFeedbackMessageRequest("Injected into someone else's ticket"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.FeedbackMessages.AnyAsync(m => m.FeedbackReportId == reportId)).Should().BeFalse();
    }

    [Fact]
    public async Task FeedbackMessages_TheSubmitter_CanReadTheirOwnTicket()
    {
        Guid userId = Guid.NewGuid();
        Guid reportId = await SeedFeedbackAsync(userId);
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Get, $"/api/v1/feedback/{reportId}/messages",
            BuildToken(userId, "listener"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ── Saved images ───────────────────────────────────────────────────────────

    [Fact]
    public async Task SavedImages_OneUsersUnsave_LeavesAnotherUsersSaveAlone()
    {
        Artist artist = await SeedArtistAsync(Guid.NewGuid(), "Saved", portfolioUrl: "https://img.test/saved.jpg");
        Guid imageId;
        Guid saver = Guid.NewGuid();
        await using (AppDbContext seed = fixture.CreateDbContext())
        {
            imageId = await seed.PortfolioImages.Where(p => p.ArtistId == artist.Id).Select(p => p.Id).SingleAsync();
            seed.SavedPortfolioImages.Add(new SavedPortfolioImage { UserId = saver, PortfolioImageId = imageId });
            await seed.SaveChangesAsync();
        }
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await SendAsync(client, HttpMethod.Delete, $"/api/v1/saved-images/{imageId}",
            BuildToken(Guid.NewGuid(), "listener"));

        response.IsSuccessStatusCode.Should().BeTrue();
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.SavedPortfolioImages.AnyAsync(s => s.UserId == saver && s.PortfolioImageId == imageId)).Should().BeTrue();
    }

    // ── Seed and host helpers ──────────────────────────────────────────────────

    private async Task<Artist> SeedArtistAsync(Guid userId, string firstName, string? portfolioUrl = null)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Artist artist = new() { UserId = userId, FirstName = firstName, LastName = "Tester", Email = $"{Guid.NewGuid():N}@test.local" };
        db.Artists.Add(artist);
        if (portfolioUrl is not null)
            db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = portfolioUrl });
        await db.SaveChangesAsync();
        return artist;
    }

    private async Task<Artist> ReloadArtistAsync(Guid artistId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Artists.AsNoTracking().SingleAsync(a => a.Id == artistId);
    }

    private async Task<Guid> SeedArtistReviewAsync(Guid artistId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Review review = Review.ForArtist(artistId, Guid.NewGuid(), "A Listener", 5, "Great tracks.");
        db.Reviews.Add(review);
        await db.SaveChangesAsync();
        return review.Id;
    }

    private async Task<Guid> SeedFeedbackAsync(Guid submitterUserId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        FeedbackReport report = FeedbackReport.Create(submitterUserId, "listener", FeedbackType.SupportRequest,
            "Need help", "Something went wrong with my account.");
        db.FeedbackReports.Add(report);
        await db.SaveChangesAsync();
        return report.Id;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, string token, object? body = null)
    {
        HttpRequestMessage request = new(method, url);
        request.Headers.Add("Authorization", $"Bearer {token}");
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        return await client.SendAsync(request);
    }

    private async Task<IHost> BuildHost()
    {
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
                    services.AddRouting();
                    services.AddHttpContextAccessor();
                    services.AddScoped<ICurrentUser, CurrentUserService>();
                    services.AddSingleton(Substitute.For<IIdentityService>());
                    services.AddSingleton(Substitute.For<IRealtimeNotifier>());
                    services.AddSingleton(Substitute.For<IJobScheduler>());
                    services.AddSingleton(Substitute.For<IR2Service>());

                    services.AddDbContext<AppDbContext>(options =>
                        options.UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql));
                    services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

                    Assembly applicationAssembly = typeof(ValidationBehavior<,>).Assembly;
                    services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(applicationAssembly));
                    services.AddValidatorsFromAssembly(applicationAssembly);
                    services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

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
                        endpoints.MapArtistEndpoints();
                        endpoints.MapReviewEndpoints();
                        endpoints.MapFeedbackEndpoints();
                        endpoints.MapSavedImagesEndpoints();
                    });
                });
            });

        return await builder.StartAsync();
    }

    private static string BuildToken(Guid userId, string role) =>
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
