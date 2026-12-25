using SynthCrate.Domain.Entities;

namespace SynthCrate.Application.Auth.Sessions;

/// <summary>
/// D68 (SE6): what "Your devices" calls a device, from the parsed browser and system ("Firefox on Windows"). The raw
/// user agent is never stored. The parser's own names carry the platform ("Mobile Safari", "Chrome Mobile iOS"), which
/// the system already says, so it is dropped from the browser's name.
/// </summary>
public static class DeviceLabel
{
    /// <summary>What the parser answers when it doesn't know.</summary>
    private const string Unknown = "Other";

    public static string? From(string? browser, string? os)
    {
        string? browserName = Known(browser) is string b ? WithoutPlatform(b) : null;
        string? systemName = Known(os) is string s ? SystemName(s) : null;

        string? label = (browserName, systemName) switch
        {
            (null, null) => null,
            (null, _) => systemName,
            (_, null) => browserName,
            _ => $"{browserName} on {systemName}",
        };
        return label is { Length: > UserSession.DeviceLabelMaxLength } ? label[..UserSession.DeviceLabelMaxLength] : label;
    }

    private static string? Known(string? name) =>
        string.IsNullOrWhiteSpace(name) || string.Equals(name, Unknown, StringComparison.OrdinalIgnoreCase) ? null : name.Trim();

    private static string WithoutPlatform(string browser)
    {
        string[] words = browser.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not ("Mobile" or "iOS")).ToArray();
        return words.Length == 0 ? browser : string.Join(' ', words);
    }

    private static string SystemName(string os) => os == "Mac OS X" ? "macOS" : os;
}
