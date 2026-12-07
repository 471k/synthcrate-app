using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using StackExchange.Redis;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Infrastructure.Extensions;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>A clock a test moves forward (an emailed link's 30 minutes pass without waiting).</summary>
public sealed class MovableClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>
/// D51: the account-confirmation services as the API registers them (<see cref="AccountActionLinkRegistration"/>),
/// on a real Redis, with the audit log behaviour on. No signing key is configured: the test environment gets one
/// generated for the host (AC1), so no key lives in a test or a fixture.
/// </summary>
public static class AccountProofHost
{
    public static void AddAccountProofs(this IServiceCollection services, IConnectionMultiplexer redis, TimeProvider? clock = null)
    {
        services.AddSingleton(redis);
        services.AddAccountActionLinks(new ConfigurationBuilder().Build(), new HostingEnvironment { EnvironmentName = "Testing" });
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
        // Registered after ApiTestHost's system clock, so this one is resolved.
        if (clock is not null) services.AddSingleton(clock);
    }
}
