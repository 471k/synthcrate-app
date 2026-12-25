using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using SynthCrate.API.Extensions;
using SynthCrate.API.Middleware;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// A real pipeline (exception middleware, JWT auth, policies, MediatR + validators) on the test database, mapping
/// only the endpoint groups a test names. Same shape as OwnershipEndpointTests' host, shared for the risk-areas tests.
/// Outside services are substitutes unless a test replaces them.
/// </summary>
public static class ApiTestHost
{
    internal const string SigningKeyValue = "api-test-host-signing-key-at-least-32-bytes!";

    public static async Task<IHost> StartAsync(
        DatabaseFixture fixture,
        Action<IEndpointRouteBuilder> mapEndpoints,
        Action<IServiceCollection>? configureServices = null,
        Action<IApplicationBuilder>? configurePipeline = null,
        Action<IServiceCollection>? authentication = null)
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
                    services.AddSingleton(TimeProvider.System);
                    services.AddScoped<ICurrentUser, CurrentUserService>();
                    // Every caller's email is confirmed (D68); a test about that registers the real service after this one.
                    IIdentityService identity = Substitute.For<IIdentityService>();
                    identity.IsEmailConfirmedAsync(default, default).ReturnsForAnyArgs(true);
                    services.AddSingleton(identity);
                    services.AddSingleton(Substitute.For<IRealtimeNotifier>());
                    // D68: no limit on wrong passwords unless a test registers the real counters.
                    services.AddSingleton(Substitute.For<SynthCrate.Application.Auth.SignIn.ISignInAttempts>());
                    services.AddSingleton(Substitute.For<IJobScheduler>());
                    services.AddSingleton(Substitute.For<IR2Service>());
                    services.AddSingleton(Substitute.For<IAudioStorage>());
                    // Creator upload limits (risk-areas P3): the real service on the test database, default options.
                    services.AddSingleton<Microsoft.Extensions.Caching.Distributed.IDistributedCache>(
                        new Microsoft.Extensions.Caching.Distributed.MemoryDistributedCache(
                            Microsoft.Extensions.Options.Options.Create(new Microsoft.Extensions.Caching.Memory.MemoryDistributedCacheOptions())));
                    services.AddSingleton(Substitute.For<IDormantStudioContext>());
                    services.AddLogging();
                    services.AddOptions<SynthCrate.Application.Uploads.UploadOptions>();
                    services.AddScoped<IPlanLimitService, PlanLimitService>();
                    services.AddSingleton<IAudioInspector, NotConfiguredAudioInspector>();

                    services.AddDbContext<AppDbContext>(options =>
                        options.UseMySql(fixture.ConnectionString, DatabaseServerVersion.MySql));
                    services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

                    Assembly applicationAssembly = typeof(ValidationBehavior<,>).Assembly;
                    services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(applicationAssembly));
                    services.AddValidatorsFromAssembly(applicationAssembly);
                    services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
                    services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ConfirmedEmailBehavior<,>));

                    (authentication ?? AddTestAuthentication)(services);
                    services.AddApiAuthorization();
                    // D50: a track edit drops cached pages when a published track's genre changes. A test that looks at
                    // the cache registers its own after these (the last registration wins).
                    services.AddSingleton(Substitute.For<SynthCrate.Application.Catalog.ICatalogCache>());
                    services.AddScoped<SynthCrate.Application.Catalog.CatalogChangeEffects>();
                    configureServices?.Invoke(services);
                });
                webBuilder.Configure(app =>
                {
                    configurePipeline?.Invoke(app);
                    app.UseMiddleware<ExceptionMiddleware>();
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(mapEndpoints);
                });
            });

        return await builder.StartAsync();
    }

    private static void AddTestAuthentication(IServiceCollection services) =>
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

    public static string Token(Guid userId, string role) =>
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

    public static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, string? token, object? body = null)
    {
        using HttpRequestMessage request = new(method, url);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        if (token is not null) request.Headers.Authorization = new("Bearer", token);
        return await client.SendAsync(request);
    }

    public static async Task<string?> ReadMessageAsync(HttpResponseMessage response)
    {
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("message").GetString();
    }
}
