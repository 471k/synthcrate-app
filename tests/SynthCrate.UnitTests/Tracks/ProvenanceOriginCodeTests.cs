using FluentAssertions;
using SynthCrate.Application.Tracks;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.UnitTests.Tracks;

/// <summary>
/// D58 (PD132): a row's five part origins as one five-letter code in the parts' fixed order (composition, lyrics,
/// vocals, instrumentation, post-production): A = AI, S = AI-assisted, H = person, N = none.
/// </summary>
public class ProvenanceOriginCodeTests
{
    private static ProvenanceParts Parts(PartOrigin composition, PartOrigin lyrics, PartOrigin vocals,
        PartOrigin instrumentation, PartOrigin postProduction) =>
        new(new(composition), new(lyrics), new(vocals), new(instrumentation), new(postProduction));

    [Theory]
    [InlineData(PartOrigin.AiGenerated, 'A')]
    [InlineData(PartOrigin.AiAssisted, 'S')]
    [InlineData(PartOrigin.Human, 'H')]
    [InlineData(PartOrigin.NotApplicable, 'N')]
    public void For_MapsEachOriginToItsLetter(PartOrigin origin, char expected)
    {
        ProvenanceOriginCode.For(origin).Should().Be(expected);
    }

    [Fact]
    public void For_CoversEveryOriginTheDomainHas()
    {
        Enum.GetValues<PartOrigin>().Select(ProvenanceOriginCode.For).Should().OnlyHaveUniqueItems().And.HaveCount(4);
    }

    [Fact]
    public void For_RefusesAnOriginOutsideTheEnum()
    {
        Action act = () => ProvenanceOriginCode.For((PartOrigin)99);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Of_WritesTheFivePartsInTheirFixedOrder_WhenEveryOriginDiffers()
    {
        // Five parts and four origins: four different letters, one repeated in the last place.
        string code = ProvenanceOriginCode.Of(
            Parts(PartOrigin.AiGenerated, PartOrigin.Human, PartOrigin.AiAssisted, PartOrigin.NotApplicable, PartOrigin.Human));
        code.Should().Be("AHSNH");
    }

    [Fact]
    public void Of_PutsEachOriginInEveryPosition()
    {
        PartOrigin[] origins = Enum.GetValues<PartOrigin>();
        for (int position = 0; position < 5; position++)
        {
            foreach (PartOrigin origin in origins)
            {
                PartOrigin[] five = Enumerable.Repeat(PartOrigin.AiGenerated, 5).ToArray();
                five[position] = origin;
                string code = ProvenanceOriginCode.Of(five[0], five[1], five[2], five[3], five[4]);

                code.Should().HaveLength(5);
                code[position].Should().Be(ProvenanceOriginCode.For(origin));
                code.Where((_, i) => i != position).Should().AllBeEquivalentTo('A');
            }
        }
    }

    [Fact]
    public void Of_FollowsTheOrderOfProvenancePartsAll()
    {
        ProvenanceParts parts = Parts(PartOrigin.Human, PartOrigin.NotApplicable, PartOrigin.AiAssisted,
            PartOrigin.AiGenerated, PartOrigin.AiAssisted);
        string fromAll = new(parts.All.Select(p => ProvenanceOriginCode.For(p.Declaration.Origin)).ToArray());

        ProvenanceOriginCode.Of(parts).Should().Be(fromAll).And.Be("HNSAS");
        parts.All.Select(p => p.Part).Should().Equal(
            ProvenancePart.Composition, ProvenancePart.Lyrics, ProvenancePart.Vocals,
            ProvenancePart.Instrumentation, ProvenancePart.PostProduction);
    }

    [Fact]
    public void Of_ATrackWithoutProvenance_IsNull()
    {
        ProvenanceOriginCode.Of((TrackProvenance?)null).Should().BeNull();
    }

    [Fact]
    public void Of_AlwaysMatchesTheRowPattern()
    {
        PartOrigin[] origins = Enum.GetValues<PartOrigin>();
        foreach (PartOrigin a in origins)
            foreach (PartOrigin b in origins)
                foreach (PartOrigin c in origins)
                    ProvenanceOriginCode.Of(a, b, c, a, b).Should().MatchRegex("^[ASHN]{5}$");
    }
}
