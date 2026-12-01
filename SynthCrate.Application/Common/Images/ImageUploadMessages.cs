using System.Globalization;

namespace SynthCrate.Application.Common.Images;

/// <summary>What the uploader is told when an image is refused (D16 P3; shared by profile images and covers, D18 CV2).</summary>
public static class ImageUploadMessages
{
    public const string NotReceived = "We didn't receive the image. Try again.";
    public const string UnsupportedType = "Only JPEG, PNG or WebP images can be used.";
    public const string HasMetadata =
        "This image contains camera or location data. Upload it through SynthCrate's upload button, which removes that data.";
    public const string InvalidUploadId = "That upload isn't valid. Start it again.";

    public static string TooBig(long sizeBytes, long maxBytes) =>
        $"That image is {FormatMb(sizeBytes)}; the most allowed is {FormatMb(maxBytes)}.";

    private static string FormatMb(long bytes) =>
        $"{(bytes / (1024d * 1024d)).ToString("0.#", CultureInfo.InvariantCulture)} MB";
}
