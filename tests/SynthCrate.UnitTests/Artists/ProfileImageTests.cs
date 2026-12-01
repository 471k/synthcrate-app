using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Artists.Images;
using SynthCrate.Application.Common.Images;
using SynthCrate.Application.Artists.Validators;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Artists;

/// <summary>D16 P3: the image sniffer, the EXIF check, the ids-only keys, the validators and the CP5 delete rule.</summary>
public class ProfileImageTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static byte[] Bytes(params object[] parts)
    {
        List<byte> all = [];
        foreach (object part in parts)
        {
            switch (part)
            {
                case byte[] b: all.AddRange(b); break;
                case string s: all.AddRange(Encoding.ASCII.GetBytes(s)); break;
                case int i: all.Add((byte)i); break;
                default: throw new ArgumentException(part.GetType().Name);
            }
        }
        return all.ToArray();
    }

    private static byte[] BigEndian32(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    private static byte[] LittleEndian32(int value) => [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];

    private static byte[] PngChunk(string type, int dataLength) =>
        Bytes(BigEndian32(dataLength), type, new byte[dataLength], new byte[4]);

    private static byte[] WebPChunk(string fourCc, int size) =>
        Bytes(fourCc, LittleEndian32(size), new byte[size + (size & 1)]);

    private static byte[] Jfif => Bytes(0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, "JFIF", 0, 1, 1, 0, 0, 1, 0, 1, 0, 0);
    private static byte[] StartOfScan => Bytes(0xFF, 0xDA, 0x00, 0x02);

    // ── Sniff ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Sniff_Jpeg() => ImageSniffer.Sniff(Bytes(Jfif, StartOfScan)).Should().Be(ImageSniffer.Jpeg);

    [Fact]
    public void Sniff_Png() => ImageSniffer.Sniff(Bytes(PngSignature, PngChunk("IHDR", 13))).Should().Be(ImageSniffer.Png);

    [Fact]
    public void Sniff_WebP() => ImageSniffer.Sniff(Bytes("RIFF", LittleEndian32(20), "WEBP", WebPChunk("VP8 ", 8))).Should().Be(ImageSniffer.WebP);

    [Theory]
    [InlineData("GIF89a\u0001\u0000\u0001\u0000")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>")]
    [InlineData("RIFF\u0000\u0000\u0000\u0000WAVE")]
    [InlineData("")]
    public void Sniff_AnythingElse_IsRefused(string content) =>
        ImageSniffer.Sniff(Encoding.ASCII.GetBytes(content)).Should().BeNull();

    [Theory]
    [InlineData("image/jpeg", "jpg")]
    [InlineData("image/png", "png")]
    [InlineData("image/webp", "webp")]
    public void ForContentType_TheThreeAcceptedTypes(string contentType, string extension) =>
        ImageSniffer.ForContentType(contentType)!.Extension.Should().Be(extension);

    [Theory]
    [InlineData("image/gif")]
    [InlineData("image/svg+xml")]
    [InlineData("image/heic")]
    [InlineData(null)]
    public void ForContentType_AnythingElse_IsNull(string? contentType) => ImageSniffer.ForContentType(contentType).Should().BeNull();

    // ── EXIF ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Exif_PlainJfifJpeg_HasNone() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(Bytes(Jfif, StartOfScan)).Should().BeFalse();

    [Fact]
    public void Exif_JpegApp1ExifSegment_IsFound() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(
            Bytes(0xFF, 0xD8, 0xFF, 0xE1, 0x00, 0x10, "Exif", 0, 0, "MM", 0, 0x2A, 0, 0, 0, 8, StartOfScan)).Should().BeTrue();

    [Fact]
    public void Exif_JpegApp1AfterJfif_IsFound() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(
            Bytes(Jfif, 0xFF, 0xE1, 0x00, 0x08, "Exif", 0, 0, StartOfScan)).Should().BeTrue();

    [Fact]
    public void Exif_JpegXmpApp1_IsNotExif() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(
            Bytes(Jfif, 0xFF, 0xE1, 0x00, 0x0A, "http://", 0, StartOfScan)).Should().BeFalse();

    [Fact]
    public void Exif_BytesThatLookLikeExifAfterStartOfScan_DontCount() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(
            Bytes(Jfif, StartOfScan, 0xFF, 0xE1, 0x00, 0x08, "Exif", 0, 0)).Should().BeFalse();

    [Fact]
    public void Exif_PngWithoutExif_HasNone() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(Bytes(PngSignature, PngChunk("IHDR", 13), PngChunk("IDAT", 10), PngChunk("IEND", 0)))
            .Should().BeFalse();

    [Fact]
    public void Exif_PngExifChunk_IsFound() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(Bytes(PngSignature, PngChunk("IHDR", 13), PngChunk("eXIf", 12)))
            .Should().BeTrue();

    [Fact]
    public void Exif_WebPWithoutExif_HasNone() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(Bytes("RIFF", LittleEndian32(40), "WEBP", WebPChunk("VP8X", 10), WebPChunk("VP8 ", 9)))
            .Should().BeFalse();

    [Fact]
    public void Exif_WebPExifChunk_IsFound() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(Bytes("RIFF", LittleEndian32(40), "WEBP", WebPChunk("VP8X", 10), WebPChunk("EXIF", 7)))
            .Should().BeTrue();

    [Fact]
    public void Exif_NotAnImage_IsFalse() =>
        ImageSniffer.ContainsLocationOrCameraMetadata(Encoding.ASCII.GetBytes("Exif\0\0 is just text here")).Should().BeFalse();

    // ── Keys ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Keys_ContainOnlyHexSlashesDotsAndTheFixedWords()
    {
        Guid artistId = Guid.NewGuid();
        string uploadId = ProfileImageKeys.NewUploadId("png");
        string[] keys =
        [
            ProfileImageKeys.Incoming(artistId, uploadId),
            ProfileImageKeys.Final(artistId, ProfileImageKind.Photo, "jpg"),
            ProfileImageKeys.Final(artistId, ProfileImageKind.Header, "webp"),
        ];

        uploadId.Should().MatchRegex(CompleteProfileImageUploadValidator.UploadIdPattern);
        foreach (string key in keys)
        {
            string rest = Regex.Replace(key, "images|creators|incoming|photo|header|jpg|png|webp", "");
            rest.Should().MatchRegex("^[0-9a-f/.]+$", key);
            key.Should().StartWith(ProfileImageKeys.OwnedPrefix(artistId));
        }
        keys[0].Should().Be($"images/creators/{artistId:N}/incoming/{uploadId}");
        keys[1].Should().MatchRegex($"^images/creators/{artistId:N}/photo/[0-9a-f]{{32}}\\.jpg$");
        keys[2].Should().MatchRegex($"^images/creators/{artistId:N}/header/[0-9a-f]{{32}}\\.webp$");
    }

    [Fact]
    public void IsOwnedBy_OnlyKeysUnderTheCreatorsOwnPrefix()
    {
        Guid artistId = Guid.NewGuid();

        ProfileImageKeys.IsOwnedBy(artistId, $"images/creators/{artistId:N}/photo/a.jpg").Should().BeTrue();
        ProfileImageKeys.IsOwnedBy(artistId, $"images/creators/{Guid.NewGuid():N}/photo/a.jpg").Should().BeFalse();
        ProfileImageKeys.IsOwnedBy(artistId, $"{artistId}/avatars/a.png").Should().BeFalse();
        ProfileImageKeys.IsOwnedBy(artistId, null).Should().BeFalse();
    }

    // ── CP5: delete the replaced object only when it is the creator's own ─────

    [Fact]
    public async Task DeleteIfOwned_DeletesAnOwnedKey()
    {
        Guid artistId = Guid.NewGuid();
        string key = ProfileImageKeys.Final(artistId, ProfileImageKind.Photo, "jpg");
        IR2Service r2 = Substitute.For<IR2Service>();
        r2.TryGetObjectKey("https://cdn/x").Returns(key);

        await ProfileImageColumn.DeleteIfOwnedAsync(r2, artistId, "https://cdn/x", default);

        await r2.Received(1).DeleteAsync(key, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("someone-else")]
    [InlineData("external")]
    public async Task DeleteIfOwned_LeavesAnythingElse(string which)
    {
        Guid artistId = Guid.NewGuid();
        IR2Service r2 = Substitute.For<IR2Service>();
        r2.TryGetObjectKey("https://cdn/x").Returns(
            which == "external" ? null : ProfileImageKeys.Final(Guid.NewGuid(), ProfileImageKind.Photo, "jpg"));

        await ProfileImageColumn.DeleteIfOwnedAsync(r2, artistId, "https://cdn/x", default);

        await r2.DidNotReceiveWithAnyArgs().DeleteAsync(default!, default);
    }

    // ── Validators ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("image/jpeg", true)]
    [InlineData("image/png", true)]
    [InlineData("image/webp", true)]
    [InlineData("image/gif", false)]
    [InlineData("", false)]
    public void StartValidator_ContentType(string contentType, bool valid)
    {
        StartProfileImageUploadValidator sut = new();
        StartProfileImageUploadCommand command = new(Guid.NewGuid(), ProfileImageKind.Photo, contentType);

        if (valid) sut.ShouldBeValid(command);
        else sut.ShouldFailOn(command, "ContentType");
    }

    [Fact]
    public void StartValidator_AnUndefinedKind_Fails() =>
        new StartProfileImageUploadValidator().ShouldFailOn(new StartProfileImageUploadCommand(Guid.NewGuid(), (ProfileImageKind)7, "image/png"), "Kind");

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef.jpg", true)]
    [InlineData("0123456789abcdef0123456789abcdef.webp", true)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF.jpg", false)]
    [InlineData("0123456789abcdef0123456789abcdef.gif", false)]
    [InlineData("../0123456789abcdef0123456789abcd.jpg", false)]
    [InlineData("0123456789abcdef0123456789abcdef.jpg/x", false)]
    [InlineData("", false)]
    public void CompleteValidator_UploadId(string uploadId, bool valid)
    {
        CompleteProfileImageUploadValidator sut = new();
        CompleteProfileImageUploadCommand command = new(Guid.NewGuid(), ProfileImageKind.Header, uploadId);

        if (valid) sut.ShouldBeValid(command);
        else sut.ShouldFailOn(command, "UploadId");
    }

    [Fact]
    public void RemoveValidator_AnEmptyArtistId_Fails() =>
        new RemoveProfileImageValidator().ShouldFailOn(new RemoveProfileImageCommand(Guid.Empty, ProfileImageKind.Photo), "ArtistId");

    [Fact]
    public void TooBigMessage_ShowsMegabytes() =>
        ImageUploadMessages.TooBig(6 * 1024 * 1024 + 300_000, 5 * 1024 * 1024).Should().Be("That image is 6.3 MB; the most allowed is 5 MB.");
}
