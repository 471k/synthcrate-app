using SynthCrate.Application.Files.Queries;
using SynthCrate.Application.Files.Validators;
using SynthCrate.Contracts.Requests;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Files;

public class GetPresignedUploadUrlValidatorTests
{
    private readonly GetPresignedUploadUrlValidator _sut = new();

    private static GetPresignedUploadUrlQuery ValidQuery(
        string objectKey = "designs/photo.png",
        string contentType = "image/png") =>
        new(new PresignUploadRequest(objectKey, contentType));

    [Fact]
    public void Validate_ValidImageQuery_IsValid()
    {
        _sut.ShouldBeValid(ValidQuery("designs/photo.png", "image/png"));
    }

    // D68 (SE12): support attachments are images; nothing sends a PDF, and a video was never accepted.
    [Theory]
    [InlineData("application/pdf")]
    [InlineData("video/mp4")]
    [InlineData("video/webm")]
    [InlineData("video/quicktime")]
    [InlineData("image/svg+xml")]
    [InlineData("image/gif")]
    public void Validate_AnythingButThoseThreeImageTypes_FailsOnContentType(string contentType)
    {
        _sut.ShouldFailOn(ValidQuery(contentType: contentType), "Request.ContentType");
    }

    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("image/png")]
    [InlineData("image/webp")]
    public void Validate_AllowedContentTypes_IsValid(string contentType)
    {
        _sut.ShouldBeValid(ValidQuery("file.bin", contentType));
    }

    [Fact]
    public void Validate_EmptyObjectKey_FailsOnObjectKey()
    {
        _sut.ShouldFailOn(ValidQuery(""), "Request.ObjectKey");
    }

    [Fact]
    public void Validate_ObjectKeyExceedsMaxLength_FailsOnObjectKey()
    {
        _sut.ShouldFailOn(ValidQuery(new('x', 501)), "Request.ObjectKey");
    }

    [Fact]
    public void Validate_ObjectKeyContainsPathTraversal_FailsOnObjectKey()
    {
        _sut.ShouldFailOn(ValidQuery("../../../etc/passwd"), "Request.ObjectKey");
    }

    [Fact]
    public void Validate_EmptyContentType_FailsOnContentType()
    {
        _sut.ShouldFailOn(ValidQuery(contentType: ""), "Request.ContentType");
    }

    [Fact]
    public void Validate_DisallowedContentType_FailsOnContentType()
    {
        _sut.ShouldFailOn(ValidQuery(contentType: "application/octet-stream"), "Request.ContentType");
    }

    [Fact]
    public void Validate_ScriptContentType_FailsOnContentType()
    {
        _sut.ShouldFailOn(ValidQuery(contentType: "text/javascript"), "Request.ContentType");
    }
}
