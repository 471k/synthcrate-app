using FluentAssertions;
using FluentValidation.TestHelper;
using SynthCrate.Application.Catalog.Search;

namespace SynthCrate.UnitTests.Catalog;

/// <summary>D53 (DS3): what the search text becomes, and which requests are refused.</summary>
public class CatalogSearchTermsTests
{
    [Theory]
    [InlineData("night drive", "+night* +drive*")]
    [InlineData("  Night   Drive  ", "+Night* +Drive*")]
    [InlineData("+night -drive", "+night* +drive*")]
    [InlineData("\"night\" (drive)~ <a> @3 *x*", "+night* +drive*")]
    [InlineData("night night NIGHT", "+night*")]
    [InlineData("the night of the drive", "+night* +drive*")]
    [InlineData("DJ Shadow", "+Shadow*")]
    public void FullText_TakesEveryWordOfThreeOrMore_AsARequiredPrefix(string text, string expected)
    {
        CatalogSearchTerms terms = CatalogSearchTerms.Parse(text);

        terms.UsesFullText.Should().BeTrue();
        terms.BooleanQuery.Should().Be(expected);
    }

    [Theory]
    [InlineData("dj")]
    [InlineData("a b")]
    [InlineData("the")]
    [InlineData("+-<>()~*\"@")]
    public void NoWordTheIndexCanFind_FallsBackToAPrefixLike(string text)
    {
        CatalogSearchTerms.Parse(text).UsesFullText.Should().BeFalse();
    }

    [Fact]
    public void ThePrefixLike_EscapesItsWildcards()
    {
        CatalogSearchTerms terms = CatalogSearchTerms.Parse(" 5%_\\x ");

        terms.LikePrefix.Should().Be("5\\%\\_\\\\x%");
        terms.LikeWordPrefix.Should().Be("% 5\\%\\_\\\\x%");
    }

    [Fact]
    public void Words_AreEveryWordOfTwoOrMore_ForTheGenreAndGeneratorNames()
    {
        CatalogSearchTerms.Parse("+lo -fi a (synthwave)").Words.Should().Equal("lo", "fi", "synthwave");
        CatalogSearchTerms.Parse("the").Words.Should().Equal("the");
    }

    [Fact]
    public void AtMostEightWords_AreKept()
    {
        string text = string.Join(' ', Enumerable.Range(0, 12).Select(i => $"word{i}"));

        CatalogSearchTerms.Parse(text).BooleanQuery!.Split(' ').Should().HaveCount(CatalogSearchTerms.MaxWords);
    }
}

public class SearchCatalogValidatorTests
{
    private readonly SearchCatalogValidator _validator = new();

    [Theory]
    [InlineData("ab", null, 1)]
    [InlineData("ab", "all", 1)]
    [InlineData("night", "tracks", 10)]
    [InlineData("night", "releases", 2)]
    [InlineData("night", "creators", 1)]
    [InlineData("  ab  ", "", 1)]
    public void Accepts(string q, string? type, int page) =>
        _validator.TestValidate(new SearchCatalogQuery(q, type, page)).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("  a  ")]
    public void RefusesTooShortText(string? q) =>
        _validator.TestValidate(new SearchCatalogQuery(q, null)).ShouldHaveValidationErrorFor(x => x.Q);

    [Fact]
    public void RefusesTooLongText_WithoutRepeatingIt()
    {
        string q = new('n', 101);

        TestValidationResult<SearchCatalogQuery> result = _validator.TestValidate(new SearchCatalogQuery(q, null));

        result.ShouldHaveValidationErrorFor(x => x.Q).Should().OnlyContain(e => !e.ErrorMessage.Contains("nnnn"));
        _validator.TestValidate(new SearchCatalogQuery(new string('n', 100), null)).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("Tracks")]
    [InlineData("everything")]
    public void RefusesAnUnknownType(string type) =>
        _validator.TestValidate(new SearchCatalogQuery("night", type)).ShouldHaveValidationErrorFor(x => x.Type);

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void RefusesAPageOutsideOneToTen(int page) =>
        _validator.TestValidate(new SearchCatalogQuery("night", "tracks", page)).ShouldHaveValidationErrorFor(x => x.Page);
}
