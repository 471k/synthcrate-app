namespace SynthCrate.Application.Artists.Images;

/// <summary>
/// Profile image limits (configuration section <c>ProfileImages</c>, CP4, D16). The browser crops and resizes before
/// upload, so real uploads stay well under 1 MB; this is the server's cap for anything that skips the browser.
/// </summary>
public class ProfileImageOptions
{
    public const string SectionName = "ProfileImages";

    /// <summary>Per image. Default 5 MiB.</summary>
    public long MaxBytes { get; set; } = 5L * 1024 * 1024;
}
