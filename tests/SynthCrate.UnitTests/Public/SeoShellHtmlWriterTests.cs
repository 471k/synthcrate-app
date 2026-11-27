using System.Text.Json;
using FluentAssertions;
using SynthCrate.Application.Public;
using SynthCrate.Contracts.Responses.Public;

namespace SynthCrate.UnitTests.Public;

public class SeoShellHtmlWriterTests
{
    private const string Base = "https://synthcrate.test";

    private static PublicArtistResponse MakeArtist(
        string name = "Elena Martins",
        string slug = "elena-martins",
        string? bio = "Neo-traditional specialist.",
        string? profileImageUrl = "https://cdn.example.com/elena.jpg") =>
        new(
            Guid.NewGuid(), name, slug, bio, profileImageUrl, [], 4.8m, 5, false, []);

    // ── Studio shell ─────────────────────────────────────────────────────────────

    [Fact]
    public void BuildArtistShell_TitleDescriptionAndCanonicalMatchTheSpaPage()
    {
        string html = SeoShellHtmlWriter.BuildArtistShell(MakeArtist(), Base);

        html.Should().Contain("<title>Elena Martins — Tattoo Artist on SynthCrate</title>");
        html.Should().Contain("content=\"Neo-traditional specialist.\"");
        html.Should().Contain("rel=\"canonical\" href=\"https://synthcrate.test/artist/elena-martins\"");
    }

    [Fact]
    public void BuildArtistShell_UsesTheFallbackDescription_WhenNoBioIsSet()
    {
        string html = SeoShellHtmlWriter.BuildArtistShell(MakeArtist(bio: null), Base);

        html.Should().Contain("View the tattoo portfolio of Elena Martins.");
    }

    [Fact]
    public void BuildArtistShell_OmitsImageTags_WhenProfileImageIsNotHttps()
    {
        string html = SeoShellHtmlWriter.BuildArtistShell(MakeArtist(profileImageUrl: "http://cdn.example.com/e.jpg"), Base);

        html.Should().NotContain("og:image");
    }

    [Fact]
    public void BuildArtistShell_JsonLd_IsAPersonWithTheJobTitle()
    {
        string html = SeoShellHtmlWriter.BuildArtistShell(MakeArtist(), Base);
        JsonDocument doc = JsonDocument.Parse(ExtractJsonLd(html));

        doc.RootElement.GetProperty("@type").GetString().Should().Be("Person");
        doc.RootElement.GetProperty("jobTitle").GetString().Should().Be("Tattoo Artist");
        doc.RootElement.GetProperty("url").GetString().Should().Be("https://synthcrate.test/artist/elena-martins");
    }

    [Fact]
    public void BuildArtistShell_HtmlEncodesTheBio()
    {
        string html = SeoShellHtmlWriter.BuildArtistShell(MakeArtist(bio: "5 years of <b>experience</b> & counting"), Base);

        html.Should().NotContain("<b>experience</b>");
        html.Should().Contain("&lt;b&gt;experience&lt;/b&gt;");
    }

    private static string ExtractJsonLd(string html)
    {
        int start = html.IndexOf("application/ld+json\">", StringComparison.Ordinal) + "application/ld+json\">".Length;
        int end = html.IndexOf("</script>", start, StringComparison.Ordinal);
        return html[start..end];
    }
}
