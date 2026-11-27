using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.API.Extensions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Architecture;

/// <summary>
/// Extraction P4: a dormant module whose Features switch is off has none of its routes mapped; switched on, they are.
/// Plans are active and mapped either way. Mapping only registers routing metadata, so no handler runs.
/// </summary>
public class FeatureSwitchMappingTests
{
    // One representative route per dormant endpoint group.
    private static readonly (string Module, string Method, string Pattern)[] DormantRoutes =
    [
        ("Billing", "GET", "/api/v1/billing/subscription"),
        ("Billing", "POST", "/api/v1/webhooks/stripe/billing"),
        ("Billing", "GET", "/api/v1/platform/subscriptions"),
        ("Billing", "GET", "/api/v1/platform/mrr-history"),
        ("Payments", "POST", "/api/v1/payments/pok/connect"),
        ("PromoCodes", "GET", "/api/v1/promo-codes/"),
        ("Referrals", "GET", "/api/v1/platform/referral-codes"),
    ];

    private static List<string> MappedRoutes(FeatureSwitchOptions switches)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(Substitute.For<ISender>());
        builder.Services.AddSingleton(Substitute.For<IDormantStudioContext>());
        using WebApplication app = builder.Build();
        app.MapPlanEndpoints();
        app.MapPlatformEndpoints();
        app.MapDormantModules(switches);
        return ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(e => $"{string.Join(",", e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? [])} /{e.RoutePattern.RawText!.TrimStart('/')}")
            .ToList();
    }

    private static bool Has(List<string> routes, string method, string pattern) =>
        routes.Any(r => r.StartsWith(method, StringComparison.Ordinal)
                        && r.EndsWith(" " + pattern.TrimEnd('/'), StringComparison.Ordinal)
                        || r == $"{method} {pattern}");

    [Fact]
    public void Defaults_AreAllOff()
    {
        FeatureSwitchOptions switches = FeatureSwitchOptions.From(new ConfigurationBuilder().Build());

        switches.Billing.Enabled.Should().BeFalse();
        switches.Payments.Enabled.Should().BeFalse();
        switches.PromoCodes.Enabled.Should().BeFalse();
        switches.Referrals.Enabled.Should().BeFalse();
    }

    [Fact]
    public void ConfigurationBindsEachSwitch()
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Features:Referrals:Enabled"] = "true" })
            .Build();

        FeatureSwitchOptions switches = FeatureSwitchOptions.From(config);

        switches.Referrals.Enabled.Should().BeTrue();
        switches.Billing.Enabled.Should().BeFalse();
    }

    [Fact]
    public void AllOff_NoDormantRouteIsMapped_ButPlansAndTheAdminRoutesAre()
    {
        List<string> routes = MappedRoutes(new FeatureSwitchOptions());

        foreach ((string module, string method, string pattern) in DormantRoutes)
            Has(routes, method, pattern).Should().BeFalse($"{module} is off, so {method} {pattern} must not be mapped");

        Has(routes, "GET", "/api/v1/billing/plans").Should().BeTrue("plans are active whatever Features:Billing says");
        Has(routes, "GET", "/api/v1/platform/audit-log").Should().BeTrue();
        Has(routes, "GET", "/api/v1/platform/stats").Should().BeTrue();
    }

    [Theory]
    [InlineData("Billing")]
    [InlineData("Payments")]
    [InlineData("PromoCodes")]
    [InlineData("Referrals")]
    public void OneModuleOn_MapsItsRoutes_AndOnlyItsRoutes(string module)
    {
        FeatureSwitchOptions switches = new();
        (module switch
        {
            "Billing" => switches.Billing,
            "Payments" => switches.Payments,
            "PromoCodes" => switches.PromoCodes,
            _ => switches.Referrals,
        }).Enabled = true;

        List<string> routes = MappedRoutes(switches);

        foreach ((string m, string method, string pattern) in DormantRoutes)
            Has(routes, method, pattern).Should().Be(m == module, $"{method} {pattern} belongs to {m}");
    }
}
