namespace SynthCrate.Domain.Provenance;

/// <summary>
/// One version of the no-impersonation attestation a creator accepts (risk-areas P2.1). Versions are never edited:
/// a change is a new version, so every track records exactly which text was accepted. Version 0 is the placeholder
/// seeded until Legal provides the wording (decision F3).
/// </summary>
public class AttestationWording
{
    public const string PlaceholderText =
        "[PLACEHOLDER: Legal wording pending] I confirm this track does not impersonate a real artist.";

    private AttestationWording() { }

    public AttestationWording(int version, string text, bool isPlaceholder, DateTime effectiveFrom)
    {
        Version = version;
        Text = text;
        IsPlaceholder = isPlaceholder;
        EffectiveFrom = effectiveFrom;
    }

    public int Version { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public bool IsPlaceholder { get; private set; }
    public DateTime EffectiveFrom { get; private set; }
}
