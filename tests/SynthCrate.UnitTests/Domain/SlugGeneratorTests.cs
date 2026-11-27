using FluentAssertions;
using SynthCrate.Application.Seo;

namespace SynthCrate.UnitTests.Utilities;

public class SlugGeneratorTests
{
    [Theory]
    [InlineData("Night Drive", "night-drive")]
    [InlineData("Ça va? Déjà vu!", "ca-va-deja-vu")]
    [InlineData("  --Hello__World--  ", "hello-world")]
    [InlineData("Ölçü Ünal", "olcu-unal")]
    [InlineData("Track #2 (Remix)", "track-2-remix")]
    public void Generate_NormalisesToAsciiHyphenated(string input, string expected)
        => SlugGenerator.Generate(input).Should().Be(expected);

    [Fact]
    public void Generate_OnlyEmoji_IsEmpty() => SlugGenerator.Generate("🎵🔥").Should().BeEmpty();

    [Fact]
    public void Generate_CapsTheLengthWithoutATrailingHyphen()
    {
        string slug = SlugGenerator.Generate(string.Join(' ', Enumerable.Repeat("abcdefghi", 20)));

        slug.Length.Should().BeLessThanOrEqualTo(SlugGenerator.MaxLength);
        slug.Should().NotEndWith("-");
    }

    [Fact]
    public void WithShortId_AppendsAndStaysWithinTheCap()
    {
        Guid id = Guid.Parse("0123456789abcdef0123456789abcdef");
        SlugGenerator.WithShortId("night-drive", id).Should().Be("night-drive-01234567");
        SlugGenerator.WithShortId("", id).Should().Be("01234567");
        SlugGenerator.WithShortId(new string('a', 80), id).Length.Should().BeLessThanOrEqualTo(SlugGenerator.MaxLength);
    }
}
