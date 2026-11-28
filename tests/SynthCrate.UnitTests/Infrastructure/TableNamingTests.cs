using FluentAssertions;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.UnitTests.Infrastructure;

/// <summary>
/// Pre-run cleanup P3. The model-level checks (every mapped table snake_case, the Identity map) live in the integration
/// project's TableNamingIntegrationTests: building the MySQL model needs Pomelo, whose EF Core 9 build cannot load next
/// to the EF Core 10 InMemory provider this project uses.
/// </summary>
public class TableNamingTests
{
    [Theory]
    [InlineData("AuditLogEntries", "audit_log_entries")]
    [InlineData("PortfolioImages", "portfolio_images")]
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
