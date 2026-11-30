using FluentAssertions;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.UnitTests.Infrastructure;

/// <summary>
/// Pre-run cleanup P3. The model-level checks (every mapped table snake_case, the Identity map) live in the integration
/// project's TableNamingIntegrationTests. They were put there because building the MySQL model needed Pomelo, whose
/// EF Core 9 build could not load next to the EF Core 10 InMemory provider this project uses. The move to the Microting
/// provider on EF Core 10 (2026-11-30, PD7) removed that limit; the checks stayed where they are.
/// </summary>
public class TableNamingTests
{
    [Theory]
    [InlineData("AuditLogEntries", "audit_log_entries")]
    [InlineData("TrackAiScans", "track_ai_scans")]
    [InlineData("Artist", "artist")]
    [InlineData("artists", "artists")]
    [InlineData("help_search_logs", "help_search_logs")]
    [InlineData("Oauth2Tokens", "oauth2_tokens")]
    [InlineData("Level2Cache", "level2_cache")]
    [InlineData("Plan2Price", "plan2_price")]
    public void ToSnakeCase_ConvertsAtLowerOrDigitToUpperBoundaries(string input, string expected) =>
        TableNaming.ToSnakeCase(input).Should().Be(expected);

    [Theory]
    [InlineData("AuditLogEntries")]
    [InlineData("traffic_daily_aggregates")]
    [InlineData("Oauth2Tokens")]
    public void ToSnakeCase_IsIdempotent(string input)
    {
        string once = TableNaming.ToSnakeCase(input);

        TableNaming.ToSnakeCase(once).Should().Be(once);
    }
}
