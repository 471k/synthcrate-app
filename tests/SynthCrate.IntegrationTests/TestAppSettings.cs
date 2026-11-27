using SynthCrate.Domain.Interfaces;

namespace SynthCrate.IntegrationTests;

/// <summary>App:BaseUrl for tests: a fixed, obviously-fake site address (the production domain is open, E1).</summary>
internal sealed class TestAppSettings(string baseUrl = TestAppSettings.Site) : IAppSettings
{
    public const string Site = "https://synthcrate.test";
    public string BaseUrl => baseUrl;
}
