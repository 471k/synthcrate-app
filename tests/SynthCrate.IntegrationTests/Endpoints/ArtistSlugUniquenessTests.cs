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
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.API.Extensions;
using SynthCrate.API.Middleware;
using SynthCrate.Application.Artists;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// Pre-run cleanup P2: <c>artists.slug</c> is unique, soft-deleted slugs stay reserved, and a write that loses a race
/// to the unique index gets the same "slug already in use" error as the code check (422), never a 500. Real MySQL,
/// real migrations (the unique index comes from the regenerated baseline).
/// </summary>
[Collection("Database")]
public class ArtistSlugUniquenessTests(DatabaseFixture fixture)
{
    private const string SigningKeyValue = "artist-slug-uniqueness-test-key-at-least-32-bytes!";

    [Fact]
    public async Task TwoConcurrentSavesOfOneSlug_YieldOneSuccessAndOneCleanConflict()
    {
        string slug = UniqueSlug();
        Guid userA = Guid.NewGuid();
        Guid userB = Guid.NewGuid();
        Artist a = await SeedArtistAsync(userA);
        Artist b = await SeedArtistAsync(userB);
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage[] responses = await Task.WhenAll(
            PutSlugAsync(client, a, userA, slug),
            PutSlugAsync(client, b, userB, slug));

        responses.Select(r => r.StatusCode).Should().BeEquivalentTo(
            [HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity]);
        HttpResponseMessage conflict = responses.Single(r => r.StatusCode == HttpStatusCode.UnprocessableEntity);
        (await ReadMessageAsync(conflict)).Should().Be(ArtistSlugHelper.SlugTakenMessage(slug));

        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Artists.CountAsync(x => x.Slug == slug)).Should().Be(1);
    }

    [Fact]
    public async Task ASoftDeletedArtistsSlug_CannotBeTakenByAnother()
    {
        string slug = UniqueSlug();
        Artist deleted = await SeedArtistAsync(Guid.NewGuid(), slug, softDeleted: true);
        Guid userId = Guid.NewGuid();
        Artist other = await SeedArtistAsync(userId);
        using IHost host = await BuildHost();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await PutSlugAsync(client, other, userId, slug);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ReadMessageAsync(response)).Should().Be(ArtistSlugHelper.SlugTakenMessage(slug));
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Artists.SingleAsync(x => x.Id == other.Id)).Slug.Should().BeNull();
        (await db.Artists.IgnoreQueryFilters().SingleAsync(x => x.Id == deleted.Id)).Slug.Should().Be(slug);
    }

    [Fact]
    public async Task TheUniqueIndex_CoversSoftDeletedRows_AndIsRecognisedAsASlugConflict()
    {
        // The database itself refuses the slug, whatever the code checks; and the real driver exception is the shape
        // DuplicateKeyViolation reads (SQLSTATE 23000, "Duplicate entry ... for key '...ix_artists_slug'").
        string slug = UniqueSlug();
        await SeedArtistAsync(Guid.NewGuid(), slug, softDeleted: true);

        await using AppDbContext db = fixture.CreateDbContext();
        Artist duplicate = NewArtist(Guid.NewGuid());
        duplicate.SetSlug(slug);
        db.Artists.Add(duplicate);
        Func<Task> act = () => db.SaveChangesAsync();

        DbUpdateException ex = (await act.Should().ThrowAsync<DbUpdateException>()).Which;
        DuplicateKeyViolation.IsOn(ex, ArtistSlugHelper.SlugIndexName).Should().BeTrue();
        DuplicateKeyViolation.IsOn(ex, "ix_artists_user_id").Should().BeFalse();
    }

    [Fact]
    public async Task CreatorSignup_LosingTheSlugRace_ReturnsTheSlugError_AndLeavesNoOrphanUser()
    {
        // A concurrent sign-up with the same name saves its profile after this one picked the slug and before it
        // saves: the interceptor plays that sign-up. Real Identity store, so the compensation is checked for real.
        string email = $"{Guid.NewGuid():N}@test.local";
        string lastName = $"Race{Guid.NewGuid():N}"[..20];
        string expectedSlug = $"ana-{lastName.ToLowerInvariant()}";
        await using ServiceProvider identityServices = await BuildIdentityServicesAsync();
        IdentityService identity = new(identityServices.GetRequiredService<UserManager<IdentityUser>>(), fixture.CreateDbContext(), Substitute.For<SynthCrate.Domain.Interfaces.IUserSessionService>(), JwtConfig, TimeProvider.System);
        RaceInterceptor race = new(fixture);
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql)
            .AddInterceptors(race)
            .Options;
        await using AppDbContext db = new(options);
        IAppSettings appSettings = Substitute.For<IAppSettings>();
        appSettings.BaseUrl.Returns("https://synthcrate.test");
        RegisterCreatorHandler sut = new(identity, db, Substitute.For<IEmailRenderer>(),
            Substitute.For<INotificationService>(), appSettings, NullLogger<RegisterCreatorHandler>.Instance);

        Func<Task> act = () => sut.Handle(
            new RegisterCreatorCommand(new RegisterCreatorRequest(email, "Password1!", "Ana", lastName)), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>()
            .WithMessage(ArtistSlugHelper.SlugTakenMessage(expectedSlug));
        race.Fired.Should().BeTrue();
        await using AppDbContext check = fixture.CreateDbContext();
        (await check.Users.AnyAsync(u => u.Email == email)).Should().BeFalse("the new account is deleted again");
        (await check.Artists.AnyAsync(a => a.Email == email)).Should().BeFalse();
        (await check.Artists.CountAsync(a => a.Slug == expectedSlug)).Should().Be(1, "the winner keeps the slug");
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    private sealed class RaceInterceptor(DatabaseFixture fixture) : SaveChangesInterceptor
    {
        public bool Fired { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            EntityEntry<Artist>? added = eventData.Context?.ChangeTracker.Entries<Artist>()
                .FirstOrDefault(e => e.State == EntityState.Added);
            if (!Fired && added?.Entity.Slug is string slug)
            {
                Fired = true;
                await using AppDbContext other = fixture.CreateDbContext();
                Artist winner = NewArtist(Guid.NewGuid());
                winner.SetSlug(slug);
                other.Artists.Add(winner);
                await other.SaveChangesAsync(cancellationToken);
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private static readonly IConfiguration JwtConfig = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:SecretKey"] = SigningKeyValue,
            ["Jwt:Issuer"] = "iss",
            ["Jwt:Audience"] = "aud",
            ["Jwt:AccessTokenExpiryMinutes"] = "15",
        })
        .Build();

    private async Task<ServiceProvider> BuildIdentityServicesAsync()
    {
        ServiceCollection services = new();
        services.AddDbContext<AppDbContext>(opts => opts.UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql));
        services.AddDataProtection();
        services.AddIdentityCore<IdentityUser>(o => o.Password.RequireNonAlphanumeric = false)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();
        ServiceProvider sp = services.BuildServiceProvider();

        await using AsyncServiceScope scope = sp.CreateAsyncScope();
        RoleManager<IdentityRole> roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roles.RoleExistsAsync(RegisterCreatorHandler.CreatorRole))
            await roles.CreateAsync(new IdentityRole(RegisterCreatorHandler.CreatorRole));

        return sp;
    }

    private static async Task<string?> ReadMessageAsync(HttpResponseMessage response)
    {
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("message").GetString();
    }

    private static string UniqueSlug() => $"slug-{Guid.NewGuid():N}"[..30];

    private static Artist NewArtist(Guid userId) =>
        new() { UserId = userId, FirstName = "Slug", LastName = "Tester", Email = $"{Guid.NewGuid():N}@test.local" };

    private async Task<Artist> SeedArtistAsync(Guid userId, string? slug = null, bool softDeleted = false)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Artist artist = NewArtist(userId);
        if (slug is not null)
            artist.SetSlug(slug);
        if (softDeleted)
            artist.DeletedAt = DateTime.UtcNow;
        db.Artists.Add(artist);
        await db.SaveChangesAsync();
        return artist;
    }

    private static async Task<HttpResponseMessage> PutSlugAsync(HttpClient client, Artist artist, Guid userId, string slug)
    {
        using HttpRequestMessage request = new(HttpMethod.Put, $"/api/v1/artists/{artist.Id}")
        {
            Content = JsonContent.Create(new UpdateArtistRequest(artist.FirstName, artist.LastName, artist.Email, slug)),
        };
        request.Headers.Authorization = new("Bearer", BuildToken(userId, "creator"));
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
                    app.UseEndpoints(endpoints => endpoints.MapArtistEndpoints());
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
