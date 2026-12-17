namespace SynthCrate.Application.Uploads;

/// <summary>An audio type recognised from a file's first bytes.</summary>
public record SniffedAudio(string Format, string ContentType, string Extension);

/// <summary>
/// Recognises audio by magic bytes, never by file name or declared type (risk-areas P3.1). No package: WAV
/// (<c>RIFF....WAVE</c>), FLAC (<c>fLaC</c>), AIFF (<c>FORM....AIFF</c> or <c>AIFC</c>) and MP3 (an <c>ID3</c> tag or an
/// MPEG audio frame sync). Everything else is refused. The stored extension comes from this result.
/// </summary>
public static class AudioSniffer
{
    /// <summary>How many leading bytes the completion step reads.</summary>
    public const int PrefixLength = 16;

    public static readonly SniffedAudio Wav = new("WAV", "audio/wav", "wav");
    public static readonly SniffedAudio Flac = new("FLAC", "audio/flac", "flac");
    public static readonly SniffedAudio Aiff = new("AIFF", "audio/aiff", "aiff");
    public static readonly SniffedAudio Mp3 = new("MP3", "audio/mpeg", "mp3");

    public static SniffedAudio? Sniff(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head.Slice(8, 4).SequenceEqual("WAVE"u8))
            return Wav;
        if (head.Length >= 4 && head[..4].SequenceEqual("fLaC"u8))
            return Flac;
        if (head.Length >= 12 && head[..4].SequenceEqual("FORM"u8)
            && (head.Slice(8, 4).SequenceEqual("AIFF"u8) || head.Slice(8, 4).SequenceEqual("AIFC"u8)))
            return Aiff;
        if (head.Length >= 3 && head[..3].SequenceEqual("ID3"u8))
            return Mp3;
        if (IsMpegFrameSync(head))
            return Mp3;
        return null;
    }

    /// <summary>
    /// An MPEG audio frame header: 11 sync bits set, a valid version (not "reserved"), layer III, and a bitrate index
    /// that is neither "free" nor "bad" and a sample-rate index that is not "reserved". Stricter than the bare sync
    /// so random bytes rarely pass.
    /// </summary>
    private static bool IsMpegFrameSync(ReadOnlySpan<byte> head)
    {
        if (head.Length < 4) return false;
        if (head[0] != 0xFF || (head[1] & 0xE0) != 0xE0) return false;
        int version = (head[1] >> 3) & 0x03;
        int layer = (head[1] >> 1) & 0x03;
        int bitrate = (head[2] >> 4) & 0x0F;
        int sampleRate = (head[2] >> 2) & 0x03;
        return version != 0x01 && layer == 0x01 && bitrate is not (0x00 or 0x0F) && sampleRate != 0x03;
    }
}

/// <summary>Storage keys for audio, built only from ids the server owns (risk-areas P3.1). No user text, ever.</summary>
public static class AudioKeys
{
    public const string IncomingPrefix = "audio/incoming/";
    public const string OriginalPrefix = "audio/original/";

    /// <summary>Preview clips (PD140). One per track; the uuid changes with every render, so a stale URL never names the new clip.</summary>
    public const string PreviewPrefix = "audio/preview/";

    public static string Incoming(Guid trackId) => $"{IncomingPrefix}{trackId:N}/{Guid.NewGuid():N}";

    public static string Original(Guid trackId, SniffedAudio type) => $"{OriginalPrefix}{trackId:N}/{Guid.NewGuid():N}.{type.Extension}";

    /// <summary>A new preview key: <c>audio/preview/{trackId}/{uuid}.m4a</c>. Ids only, no user text.</summary>
    public static string Preview(Guid trackId) => $"{PreviewPrefix}{trackId:N}/{Guid.NewGuid():N}.m4a";
}
