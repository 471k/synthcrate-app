using System.Net;
using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.API.Extensions;

namespace SynthCrate.UnitTests.RateLimiting;

/// <summary>D68 phase F: which routes carry the per-user support limits, and what the default partition key is made of.</summary>
public class SupportEndpointsRateLimitingTests
{
    [Theory]
    [InlineData("/api/v1/files/presign", "support-attachment")]
    [InlineData("/api/v1/feedback", "feedback-create")]
    [InlineData("/api/v1/feedback/{id:guid}/messages", "feedback-message")]
    [InlineData("/api/v1/help/search-log", "help-search-log")]
    public void EachRoute_CarriesItsOwnLimit(string pattern, string policy)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(Substitute.For<ISender>());
        using WebApplication app = builder.Build();
        app.MapFileEndpoints();
        app.MapFeedbackEndpoints();
        app.MapHelpEndpoints();

        RouteEndpoint endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("POST"));

        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be(policy);
    }

    private static string KeyFor(string address, Guid? userId = null)
    {
        DefaultHttpContext context = new();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        if (userId is not null)
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString())], "test"));
        return RateLimitingExtensions.HashedAddressPartitionKey(context);
    }

    [Fact]
    public void TheDefaultKey_IsTheHashedAddress_WhoeverIsSignedIn()
    {
        KeyFor("203.0.113.7").Should().MatchRegex("^a:[0-9a-f]{64}$");
        KeyFor("203.0.113.7", Guid.NewGuid()).Should().Be(KeyFor("203.0.113.7"));
        KeyFor("203.0.113.8").Should().NotBe(KeyFor("203.0.113.7"));
        KeyFor("2001:db8::1").Should().MatchRegex("^a:[0-9a-f]{64}$");
    }
}
