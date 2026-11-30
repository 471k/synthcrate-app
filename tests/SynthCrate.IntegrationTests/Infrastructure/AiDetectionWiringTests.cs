using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using StackExchange.Redis;
using SynthCrate.Application.AiDetection;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services.AiDetection;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>AI detection P1: the migration applies, the options bind, and each environment gets the right detector.</summary>
[Collection("Database")]
public class AiDetectionWiringTests(DatabaseFixture fixture)
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "SynthCrate.API";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static ServiceProvider Build(string environment, Dictionary<string, string?> settings)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Substitute.For<IConnectionMultiplexer>());
        services.AddOptions<AiDetectionOptions>().Bind(configuration.GetSection(AiDetectionOptions.SectionName));
        services.AddScoped<SynthCrate.Application.Persistence.IAppDbContext>(_ => Substitute.For<SynthCrate.Application.Persistence.IAppDbContext>());
        services.AddAiDetection(configuration, new Env(environment));
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task TheMigration_CreatesTheScanTable_AndTheTrackOverrideColumn()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.TrackAiScans.CountAsync()).Should().BeGreaterThanOrEqualTo(0);
        (await db.Tracks.Select(t => t.AiScoreHiddenReason).Take(1).ToListAsync()).Should().NotBeNull();
        (await db.Database.GetAppliedMigrationsAsync()).Should().Contain(m => m.EndsWith("_AddAiDetection"));
    }

    [Fact]
    public void TheOptions_BindFromConfiguration_WithTheDocumentedDefaults()
    {
        using ServiceProvider sp = Build("Production", new() { ["AiDetection:RescanIntervalDays"] = "15", ["AiDetection:Limits:PerDay"] = "5000" });
        AiDetectionOptions o = sp.GetRequiredService<IOptions<AiDetectionOptions>>().Value;
        o.RescanIntervalDays.Should().Be(15);
        o.Limits.PerDay.Should().Be(5000);
        o.Enabled.Should().BeTrue();
        o.VendorTermsReviewed.Should().BeFalse();
        o.ChunkAiThreshold.Should().Be(50);
        o.ShLabs.BaseUrl.Should().Be("https://shlabs.music");
        o.ShLabs.ApiKey.Should().BeEmpty();
    }

    [Fact]
    public void Testing_ResolvesTheFake_DevelopmentWithoutAKeyIsNotConfigured_AndAKeySelectsShLabs()
    {
        using (ServiceProvider testing = Build("Testing", []))
            testing.GetRequiredService<IAiMusicDetector>().Should().BeOfType<FakeAiMusicDetector>();

        using (ServiceProvider dev = Build("Development", []))
            dev.GetRequiredService<IAiMusicDetector>().Should().BeOfType<NotConfiguredAiMusicDetector>()
                .Which.IsConfigured.Should().BeFalse();

        using ServiceProvider configured = Build("Production", new() { ["AiDetection:ShLabs:ApiKey"] = "placeholder-for-the-test" });
        IAiMusicDetector detector = configured.GetRequiredService<IAiMusicDetector>();
        detector.Should().BeOfType<ShLabsAiMusicDetector>();
        detector.IsConfigured.Should().BeTrue();
        detector.Vendor.Should().Be("ShLabs");
        configured.GetRequiredService<IAiDetectionQuota>().Should().BeOfType<RedisAiDetectionQuota>();
    }

    [Fact]
    public void TheFake_IsDeterministicPerTrack()
    {
        Guid track = Guid.NewGuid();
        Uri url = new($"https://r2.test/audio/original/{track:N}/x.flac");
        AiDetectionOutcome first = FakeAiMusicDetector.DefaultFor(url);
        AiDetectionOutcome second = FakeAiMusicDetector.DefaultFor(url);
        ((AiDetectionOutcome.Success)first).Result.Windows.Count(w => w.Ai >= 50)
            .Should().Be(((AiDetectionOutcome.Success)second).Result.Windows.Count(w => w.Ai >= 50));
    }
}
