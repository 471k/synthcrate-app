using FluentAssertions;
using SynthCrate.Application.Auth.Sessions;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.UnitTests.Auth;

/// <summary>D68 (SE6): what "Your devices" calls a device, from real user agents through the app's own parser.</summary>
public class DeviceLabelTests
{
    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:146.0) Gecko/20100101 Firefox/146.0", "Firefox on Windows")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36", "Chrome on Windows")]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Safari/605.1.15", "Safari on macOS")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Mobile/15E148 Safari/604.1", "Safari on iOS")]
    [InlineData("Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Mobile Safari/537.36", "Chrome on Android")]
    public void ABrowser_IsNamedWithItsSystem(string userAgent, string expected)
    {
        (_, string? browser, string? os) = new UserAgentParserService().Parse(userAgent);

        DeviceLabel.From(browser, os).Should().Be(expected);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("Other", "Other", null)]
    [InlineData("", " ", null)]
    [InlineData("Firefox", "Other", "Firefox")]
    [InlineData("Other", "Linux", "Linux")]
    [InlineData("Mobile", "Android", "Mobile on Android")]
    public void WhatTheParserDoesNotKnow_IsLeftOut(string? browser, string? os, string? expected) =>
        DeviceLabel.From(browser, os).Should().Be(expected);

    [Fact]
    public void ALongName_IsCutTo100Characters() =>
        DeviceLabel.From(new string('b', 150), "Windows").Should().HaveLength(100);
}
