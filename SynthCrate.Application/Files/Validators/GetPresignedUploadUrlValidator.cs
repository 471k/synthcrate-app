using FluentValidation;
using SynthCrate.Application.Files.Queries;

namespace SynthCrate.Application.Files.Validators;

public class GetPresignedUploadUrlValidator : AbstractValidator<GetPresignedUploadUrlQuery>
{
    private static readonly HashSet<string> AllowedContentTypes =
    [
        "image/jpeg", "image/png", "image/webp", "application/pdf"
    ];

    public GetPresignedUploadUrlValidator()
    {
        // ObjectKey is only ever used as a folder/purpose prefix now — the handler discards
        // any file name portion and generates its own (Finding 6) — but the traversal/length
        // checks below still apply to whatever prefix the client supplies.
        RuleFor(x => x.Request.ObjectKey)
            .NotEmpty()
            .MaximumLength(500)
            .Must(key => !key.Contains(".."))
            .WithMessage("ObjectKey must not contain path traversal sequences.");

        // Risk-areas P3.1: the folder part (everything before the last '/', the only part the handler keeps) may
        // hold identifiers only: letters, digits, '-' and '_' per segment. No names, spaces or other user text
        // reach a storage key. The file name part is discarded by the handler and is not checked here.
        RuleFor(x => x.Request.ObjectKey)
            .Must(HasIdentifierOnlyFolders)
            .WithMessage("ObjectKey folders may contain only letters, digits, '-' and '_'.");

        RuleFor(x => x.Request.ContentType)
            .NotEmpty()
            .Must(ct => AllowedContentTypes.Contains(ct))
            .WithMessage("ContentType must be one of: image/jpeg, image/png, image/webp, application/pdf.");
    }

    public static bool HasIdentifierOnlyFolders(string? objectKey)
    {
        if (string.IsNullOrEmpty(objectKey)) return true; // NotEmpty reports it
        string trimmed = objectKey.Trim('/');
        int lastSlash = trimmed.LastIndexOf('/');
        if (lastSlash < 0) return true;
        return trimmed[..lastSlash].Split('/').All(segment =>
            segment.Length is > 0 and <= 64 && segment.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
    }
}
