using FluentAssertions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.UnitTests.Infrastructure;

/// <summary>Risk-areas P1.2: the dev audio gateway is on an allow-list, never "anything but production".</summary>
public class AudioProcessingRegistrationTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "SynthCrate.API";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Testing", true)]
    [InlineData("Staging", false)]
    [InlineData("Production", false)]
    [InlineData("Preview", false)]
    public void UsesDevGateway_OnlyForDevelopmentAndTheTestEnvironment(string environment, bool expected) =>
        AudioProcessingRegistration.UsesDevGateway(new Env(environment)).Should().Be(expected);
}
