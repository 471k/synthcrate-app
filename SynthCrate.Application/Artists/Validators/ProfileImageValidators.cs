using FluentValidation;
using SynthCrate.Application.Artists.Images;
using SynthCrate.Application.Common.Images;

namespace SynthCrate.Application.Artists.Validators;

/// <summary>The image types the browser may upload (D16 CP4); the server checks the bytes again on completion.</summary>
public class StartProfileImageUploadValidator : AbstractValidator<StartProfileImageUploadCommand>
{
    public StartProfileImageUploadValidator()
    {
        RuleFor(x => x.ArtistId).NotEmpty();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.ContentType)
            .Must(t => ImageSniffer.ForContentType(t) is not null)
            .WithMessage(ImageUploadMessages.UnsupportedType);
    }
}

/// <summary>
/// The upload id is exactly what the start returned: 32 lowercase hex characters and a known extension. That is the
/// only part of a storage key a client ever sends, so nothing else (no slash, no dots, no user text) can reach a key.
/// </summary>
public class CompleteProfileImageUploadValidator : AbstractValidator<CompleteProfileImageUploadCommand>
{
    public const string UploadIdPattern = @"^[0-9a-f]{32}\.(jpg|png|webp)$";

    public CompleteProfileImageUploadValidator()
    {
        RuleFor(x => x.ArtistId).NotEmpty();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.UploadId).NotEmpty().Matches(UploadIdPattern).WithMessage(ImageUploadMessages.InvalidUploadId);
    }
}

public class RemoveProfileImageValidator : AbstractValidator<RemoveProfileImageCommand>
{
    public RemoveProfileImageValidator()
    {
        RuleFor(x => x.ArtistId).NotEmpty();
        RuleFor(x => x.Kind).IsInEnum();
    }
}
