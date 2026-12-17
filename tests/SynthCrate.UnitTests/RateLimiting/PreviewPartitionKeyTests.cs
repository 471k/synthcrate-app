using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using SynthCrate.API.Extensions;
using SynthCrate.Application.Previews;

namespace SynthCrate.UnitTests.RateLimiting;

/// <summary>D60 P2 (PD141): the <c>preview</c> limiter counts per hashed IP prefix, and the preview queries' validators.</summary>
public class PreviewPartitionKeyTests
{
    private static string KeyFor(string address)
    {
        DefaultHttpContext context = new();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return RateLimitingExtensions.HashedIpPrefixPartitionKey(context);
    }

    [Fact]
    public void OneIPv4Slash24_SharesOneBucket_AndTheKeyHoldsNoAddress()
    {
        string a = KeyFor("203.0.113.7"), b = KeyFor("203.0.113.250"), c = KeyFor("203.0.114.7");
        a.Should().Be(b);
        a.Should().NotBe(c);
        a.Should().StartWith("p:").And.NotContain("203").And.NotContain("113");
    }

    [Fact]
    public void OneIPv6Slash48_SharesOneBucket()
    {
        KeyFor("2001:db8:1234:1::1").Should().Be(KeyFor("2001:db8:1234:ffff::9"));
        KeyFor("2001:db8:1234::1").Should().NotBe(KeyFor("2001:db8:1235::1"));
    }

    [Fact]
    public void ASignedInCaller_IsCountedByPrefixToo()
    {
        DefaultHttpContext signedIn = new();
        signedIn.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.4");
        signedIn.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "test"));
        RateLimitingExtensions.HashedIpPrefixPartitionKey(signedIn).Should().Be(KeyFor("198.51.100.200"));
    }

    [Theory]
    [InlineData("night-drive", true)]
    [InlineData("a1", true)]
    [InlineData("", false)]
    [InlineData("Night-Drive", false)]
    [InlineData("-leading", false)]
    [InlineData("has space", false)]
    [InlineData("../etc", false)]
    public void PublicPreviewSlug_Validator(string slug, bool valid) =>
        new GetTrackPreviewValidator().Validate(new GetTrackPreviewQuery(slug)).IsValid.Should().Be(valid);

    [Fact]
    public void PublicPreviewSlug_IsAtMost80Characters()
    {
        new GetTrackPreviewValidator().Validate(new GetTrackPreviewQuery(new string('a', 80))).IsValid.Should().BeTrue();
        new GetTrackPreviewValidator().Validate(new GetTrackPreviewQuery(new string('a', 81))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void CreatorPreview_NeedsATrackId() =>
        new GetCreatorTrackPreviewValidator().Validate(new GetCreatorTrackPreviewQuery(Guid.Empty)).IsValid.Should().BeFalse();

    [Theory]
    [InlineData("audio/preview/abc/def.m4a", 0, 120_000, true)]
    [InlineData("audio/original/abc/def.wav", 0, 120_000, false)]
    [InlineData(null, 0, 120_000, false)]
    [InlineData("audio/preview/abc/def.m4a", null, 120_000, false)]
    [InlineData("audio/preview/abc/def.m4a", 0, 0, false)]
    public void OnlyAPreviewKeyWithAWindow_IsEverSigned(string? key, int? start, int? duration, bool servable) =>
        PreviewLinks.IsServable(key, start, duration).Should().Be(servable);
}
