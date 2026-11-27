namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// The AES-256-GCM key <see cref="AesTokenEncryptor"/> uses for stored OAuth tokens and webhook
/// secrets: 32 bytes, base64. It lived under <c>Instagram:TokenEncryptionKey</c> in the template;
/// the Instagram sync was removed in the extraction (2026-11-25) and the key moved here.
/// </summary>
public class TokenEncryptionOptions
{
    public const string Section = "TokenEncryption";

    public string Key { get; init; } = "";
}
