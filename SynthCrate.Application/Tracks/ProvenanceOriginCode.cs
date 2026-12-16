using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.Tracks;

/// <summary>
/// D58 (PD132): a track row's five part origins as one compact string, so a list row can draw the five lines without a
/// second request. Five characters in the parts' fixed order (composition, lyrics, vocals, instrumentation,
/// post-production, as <see cref="ProvenanceParts.All"/>): <c>A</c> = made by AI, <c>S</c> = AI-assisted, <c>H</c> = made
/// by a person, <c>N</c> = none in this track. Public data only: the same origins are on the public track page.
/// </summary>
public static class ProvenanceOriginCode
{
    /// <summary>The letter for one origin.</summary>
    public static char For(PartOrigin origin) => origin switch
    {
        PartOrigin.AiGenerated => 'A',
        PartOrigin.AiAssisted => 'S',
        PartOrigin.Human => 'H',
        PartOrigin.NotApplicable => 'N',
        _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "Unknown part origin."),
    };

    /// <summary>The five-letter code, in the parts' fixed order.</summary>
    public static string Of(PartOrigin composition, PartOrigin lyrics, PartOrigin vocals, PartOrigin instrumentation,
        PartOrigin postProduction) =>
        new([For(composition), For(lyrics), For(vocals), For(instrumentation), For(postProduction)]);

    /// <summary>The five-letter code of a declaration.</summary>
    public static string Of(ProvenanceParts parts) =>
        Of(parts.Composition.Origin, parts.Lyrics.Origin, parts.Vocals.Origin, parts.Instrumentation.Origin,
            parts.PostProduction.Origin);

    /// <summary>The code of a track's provenance, or null when the track has none.</summary>
    public static string? Of(TrackProvenance? provenance) => provenance is null ? null : Of(provenance.Parts);
}
