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
}
