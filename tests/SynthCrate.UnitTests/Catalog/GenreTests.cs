using FluentAssertions;
using SynthCrate.Application.Catalog.Genres;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Infrastructure.Persistence.Configurations;

namespace SynthCrate.UnitTests.Catalog;

/// <summary>D50 (PD99, PD104, PD105, PD108): genre slugs (GS3, GS4), the genre entity (GS2) and the seeded list.</summary>
public class GenreSlugTests
{
    [Theory]
    [InlineData("House", "house")]
    [InlineData("Drum & Bass", "drum-and-bass")]
    [InlineData("Melodic House & Techno", "melodic-house-and-techno")]
    [InlineData("R&B", "r-and-b")]
    [InlineData("Ambient / Experimental", "ambient-experimental")]
    [InlineData("140 / Grime", "140-grime")]
    [InlineData("Psy-Trance", "psy-trance")]
    [InlineData("Lo-fi", "lo-fi")]
    [InlineData("  Nu Disco / Disco  ", "nu-disco-disco")]
    [InlineData("Raw / Deep / Hypnotic", "raw-deep-hypnotic")]
    [InlineData("Électro Français", "electro-francais")]
    [InlineData("Baile Funk (São Paulo)", "baile-funk-sao-paulo")]
    [InlineData("UK Garage!!!", "uk-garage")]
    [InlineData("---", "")]
    [InlineData("&", "and")]
    [InlineData("日本語", "")]
    public void From_MakesAnAsciiLowerCaseSlug(string name, string expected) =>
        GenreSlug.From(name).Should().Be(expected);

    [Fact]
    public void From_CutsAtEightyCharacters_WithoutATrailingHyphen()
    {
        string slug = GenreSlug.From(string.Concat(Enumerable.Repeat("abcdefghi ", 12)));
        slug.Length.Should().BeLessThanOrEqualTo(GenreSlug.MaxLength);
        slug.Should().NotEndWith("-");
        slug.Should().StartWith("abcdefghi-abcdefghi-");
    }

    [Theory]
    [InlineData("techno", "Raw / Deep / Hypnotic", "techno-raw-deep-hypnotic")]
    [InlineData("trance", "Raw / Deep / Hypnotic", "trance-raw-deep-hypnotic")]
    [InlineData("house", "Deep House", "house-deep-house")]
    [InlineData("drum-and-bass", "Jump Up", "drum-and-bass-jump-up")]
    [InlineData("house", "???", "")]
    public void ForSubGenre_PutsTheFamilySlugFirst(string family, string name, string expected) =>
        GenreSlug.ForSubGenre(family, name).Should().Be(expected);

    [Fact]
    public void ForSubGenre_StaysWithinEightyCharacters()
    {
        string slug = GenreSlug.ForSubGenre("melodic-house-and-techno", string.Concat(Enumerable.Repeat("very long name ", 8)));
        slug.Length.Should().BeLessThanOrEqualTo(GenreSlug.MaxLength);
        slug.Should().StartWith("melodic-house-and-techno-very-long-name");
        slug.Should().NotEndWith("-");
    }

    [Fact]
    public void Unique_KeepsAFreeSlug_AndNumbersATakenOne()
    {
        GenreSlug.Unique("house", new HashSet<string>()).Should().Be("house");
        GenreSlug.Unique("house", new HashSet<string> { "house" }).Should().Be("house-2");
        GenreSlug.Unique("house", new HashSet<string> { "house", "house-2", "house-3" }).Should().Be("house-4");
    }

    [Fact]
    public void Unique_ShortensTheBase_SoTheNumberedSlugStillFits()
    {
        string full = new('a', GenreSlug.MaxLength);
        string numbered = GenreSlug.Unique(full, new HashSet<string> { full });
        numbered.Length.Should().Be(GenreSlug.MaxLength);
        numbered.Should().EndWith("-2");
    }
}

public class GenreEntityTests
{
    [Fact]
    public void ANewGenre_IsActive_AndAFamilyUnlessItHasAParent()
    {
        Genre family = new("House", "house");
        Genre sub = new("Deep House", "house-deep-house", family.Id);

        family.IsActive.Should().BeTrue();
        family.IsFamily.Should().BeTrue();
        sub.IsFamily.Should().BeFalse();
        sub.ParentGenreId.Should().Be(family.Id);
    }

    [Fact]
    public void Rename_ChangesTheName_AndNeverTheSlug()
    {
        Genre genre = new("Drum & Bass", "drum-and-bass");
        genre.Rename("  Drum and Bass  ");
        genre.Name.Should().Be("Drum and Bass");
        genre.Slug.Should().Be("drum-and-bass");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Rename_RefusesAnEmptyName(string name)
    {
        Genre genre = new("House", "house");
        genre.Invoking(g => g.Rename(name)).Should().Throw<BusinessRuleViolationException>();
        genre.Name.Should().Be("House");
    }

    [Fact]
    public void Rename_RefusesANameOverTheLimit()
    {
        Genre genre = new("House", "house");
        genre.Invoking(g => g.Rename(new string('x', Genre.NameMaxLength + 1))).Should().Throw<BusinessRuleViolationException>();
        genre.Rename(new string('x', Genre.NameMaxLength));
        genre.Name.Length.Should().Be(Genre.NameMaxLength);
    }

    [Fact]
    public void SetActive_SwitchesTheGenreOffAndOn()
    {
        Genre genre = new("House", "house");
        genre.SetActive(false);
        genre.IsActive.Should().BeFalse();
        genre.SetActive(true);
        genre.IsActive.Should().BeTrue();
    }
}

public class GenreSeedTests
{
    [Fact]
    public void TheSeed_IsThePd108List_FifteenFamiliesAndThirtySevenSubGenres()
    {
        GenreSeed.Families.Should().HaveCount(15);
        GenreSeed.SubGenres.Should().HaveCount(37);
        GenreSeed.Families.Should().OnlyContain(f => f.ParentGenreId == null);
        GenreSeed.All.Select(g => g.Id).Should().OnlyHaveUniqueItems();
        GenreSeed.All.Select(g => g.Slug).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void EverySeededSlug_FollowsTheSlugRule()
    {
        foreach (GenreSeed.Row family in GenreSeed.Families)
            family.Slug.Should().Be(GenreSlug.From(family.Name), family.Name);

        Dictionary<Guid, GenreSeed.Row> families = GenreSeed.Families.ToDictionary(f => f.Id);
        foreach (GenreSeed.Row sub in GenreSeed.SubGenres)
        {
            families.Should().ContainKey(sub.ParentGenreId!.Value, $"{sub.Name} must hang under a family (one level, GS1)");
            sub.Slug.Should().Be(GenreSlug.ForSubGenre(families[sub.ParentGenreId.Value].Slug, sub.Name), sub.Name);
        }
    }

    [Fact]
    public void TheSeed_ListsFamiliesAlphabetically_AndEachFamilysSubGenresToo()
    {
        GenreSeed.Families.Select(f => f.Name).Should().BeInAscendingOrder(StringComparer.InvariantCultureIgnoreCase);
        foreach (IGrouping<Guid?, GenreSeed.Row> group in GenreSeed.SubGenres.GroupBy(s => s.ParentGenreId))
            group.Select(s => s.Name).Should().BeInAscendingOrder(StringComparer.InvariantCultureIgnoreCase);
    }

    [Fact]
    public void TheSeed_HoldsTheFamiliesAndSubGenresPhiApproved()
    {
        GenreSeed.Families.Select(f => f.Name).Should().Equal(
            "Afro & Latin", "Ambient / Experimental", "Bass / Club", "Dance / Pop", "Downtempo", "Drum & Bass", "Electro",
            "Electronica", "Hard Dance", "House", "Indie Dance", "Melodic House & Techno", "Synthwave", "Techno", "Trance");
        GenreSeed.SubGenres.Where(s => s.ParentGenreId == GenreSeed.House).Select(s => s.Name).Should().Equal(
            "Bass House", "Deep House", "Funky House", "Jackin House", "Melodic House", "Organic House", "Progressive House", "Tech House");
        GenreSeed.SubGenres.Where(s => s.ParentGenreId == GenreSeed.Techno).Select(s => s.Slug).Should().Equal(
            "techno-hard-techno", "techno-minimal-deep-tech", "techno-peak-time-driving", "techno-raw-deep-hypnotic");
        GenreSeed.SubGenres.Where(s => s.ParentGenreId == GenreSeed.Trance).Select(s => s.Slug).Should().Contain("trance-raw-deep-hypnotic");
        GenreSeed.SubGenres.Should().NotContain(s => s.ParentGenreId == GenreSeed.Electro || s.ParentGenreId == GenreSeed.Electronica
            || s.ParentGenreId == GenreSeed.AmbientExperimental || s.ParentGenreId == GenreSeed.MelodicHouseAndTechno);
        GenreSeed.SubGenre("house-deep-house").Should().NotBe(Guid.Empty);
    }
}
