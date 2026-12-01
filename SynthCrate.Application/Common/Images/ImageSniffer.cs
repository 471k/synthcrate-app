using System.Buffers.Binary;

namespace SynthCrate.Application.Common.Images;

/// <summary>An image type recognised from a file's first bytes.</summary>
public record SniffedImage(string Format, string ContentType, string Extension);

/// <summary>
/// Recognises uploaded images (profile images, release covers) by magic bytes, never by file name or declared type
/// (CP4, D16; shared since D18 CV2), modelled on <c>AudioSniffer</c>. No package: JPEG (<c>FF D8 FF</c>), PNG (the
/// 8-byte signature) and WebP (<c>RIFF....WEBP</c>). Everything else (GIF, SVG, HEIC, ...) is refused.
/// </summary>
public static class ImageSniffer
{
    /// <summary>How many leading bytes the completion step reads: enough for a JPEG's EXIF segment (at most 64 KiB).</summary>
    public const int PrefixLength = 65536;

    public static readonly SniffedImage Jpeg = new("JPEG", "image/jpeg", "jpg");
    public static readonly SniffedImage Png = new("PNG", "image/png", "png");
    public static readonly SniffedImage WebP = new("WebP", "image/webp", "webp");

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The image type for a declared content type, or null when it isn't one SynthCrate accepts.</summary>
    public static SniffedImage? ForContentType(string? contentType) => contentType switch
    {
        "image/jpeg" => Jpeg,
        "image/png" => Png,
        "image/webp" => WebP,
        _ => null,
    };

    public static SniffedImage? Sniff(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
            return Jpeg;
        if (head.Length >= 8 && head[..8].SequenceEqual(PngSignature))
            return Png;
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head.Slice(8, 4).SequenceEqual("WEBP"u8))
            return WebP;
        return null;
    }

    /// <summary>
    /// True when the prefix holds EXIF data, which can carry GPS location and camera details: a JPEG APP1 segment
    /// starting <c>Exif\0\0</c>, a PNG <c>eXIf</c> chunk or a WebP <c>EXIF</c> chunk. Walks the format's own structure
    /// (segments or chunks) within the prefix, so image data that happens to contain those bytes doesn't count. XMP
    /// metadata isn't inspected; server-side re-encoding, which would strip everything, is an open item (D16 §2).
    /// </summary>
    public static bool ContainsLocationOrCameraMetadata(ReadOnlySpan<byte> head) => Sniff(head) switch
    {
        { Format: "JPEG" } => JpegHasExif(head),
        { Format: "PNG" } => PngHasExif(head),
        { Format: "WebP" } => WebPHasExif(head),
        _ => false,
    };

    private static bool JpegHasExif(ReadOnlySpan<byte> head)
    {
        int i = 2; // after SOI (FF D8)
        while (i + 4 <= head.Length)
        {
            if (head[i] != 0xFF) return false; // not at a marker: malformed, nothing more to read
            byte marker = head[i + 1];
            if (marker == 0xFF) { i++; continue; } // fill byte
            if (marker is 0xD9 or 0xDA) return false; // end of image, or start of scan: no metadata after this
            if (marker is 0x01 or (>= 0xD0 and <= 0xD7)) { i += 2; continue; } // markers without a length
            int length = BinaryPrimitives.ReadUInt16BigEndian(head.Slice(i + 2, 2)); // includes the 2 length bytes
            if (length < 2) return false;
            if (marker == 0xE1)
            {
                ReadOnlySpan<byte> payload = head.Slice(i + 4, Math.Min(length - 2, head.Length - (i + 4)));
                if (payload.Length >= 6 && payload[..6].SequenceEqual("Exif\0\0"u8)) return true;
            }
            i += 2 + length;
        }
        return false;
    }

    private static bool PngHasExif(ReadOnlySpan<byte> head)
    {
        int i = 8; // after the signature
        while (i + 8 <= head.Length)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(head.Slice(i, 4));
            ReadOnlySpan<byte> type = head.Slice(i + 4, 4);
            if (type.SequenceEqual("eXIf"u8)) return true;
            if (type.SequenceEqual("IEND"u8)) return false;
            long next = i + 12L + length; // length, type, data, CRC
            if (next > int.MaxValue) return false;
            i = (int)next;
        }
        return false;
    }

    private static bool WebPHasExif(ReadOnlySpan<byte> head)
    {
        int i = 12; // after RIFF, size, WEBP
        while (i + 8 <= head.Length)
        {
            ReadOnlySpan<byte> fourCc = head.Slice(i, 4);
            if (fourCc.SequenceEqual("EXIF"u8)) return true;
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(head.Slice(i + 4, 4));
            long next = i + 8L + size + (size & 1); // chunks are padded to an even size
            if (next > int.MaxValue) return false;
            i = (int)next;
        }
        return false;
    }
}
