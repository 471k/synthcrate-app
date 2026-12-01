namespace SynthCrate.Application.Catalog.Covers;

/// <summary>
/// Release cover limits (configuration section <c>ReleaseCovers</c>, D18 CV4). The browser crops to a square and
/// re-encodes to a JPEG of at most 3000×3000 before upload, so real uploads stay well under this; it is the server's
/// cap for anything that skips the browser, matching distributors' "about 10 MB" ceiling.
/// </summary>
public class ReleaseCoverOptions
{
    public const string SectionName = "ReleaseCovers";

    /// <summary>Per cover. Default 10 MiB.</summary>
    public long MaxBytes { get; set; } = 10L * 1024 * 1024;
}
