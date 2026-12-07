using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.UnitTests.Helpers;

/// <summary>Complete, attested provenance for tests that need a publishable track (risk-areas P2).</summary>
public static class ProvenanceFakes
{
    public static readonly IReadOnlySet<int> KnownVersions = new HashSet<int> { 0 };

    public static Track WithAttestedProvenance(this Track track, DateTime now, Guid? generatorId = null)
    {
        TrackProvenance p = track.EnsureProvenance(now);
        p.Declare(new ProvenanceDetails(generatorId ?? Guid.NewGuid(), false, "v5", null,
            ProvenanceParts.FromV1(VocalsMode.SyntheticVocals, HumanEditing.Edited), "Pro", DownloadChannel.GeneratorWebsite,
            null), now);
        p.Attest(0, Guid.NewGuid(), now);
        return track;
    }

    /// <summary>
    /// Publishes the track as it stands. A track with no genre ends up published without one, as tracks published
    /// before the genre rule are (D50 GS6, PD101): the rule is part of the publish transition only.
    /// </summary>
    public static void PublishAsSeeded(this Track track, DateTime now)
    {
        bool withoutGenre = track.GenreId is null;
        if (withoutGenre) track.Edit(track.Title, Guid.NewGuid(), null, now);
        track.Publish(now, KnownVersions);
        if (withoutGenre) track.Edit(track.Title, null, null, now);
    }
}
