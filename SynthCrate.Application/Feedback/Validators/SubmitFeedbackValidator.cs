using FluentValidation;
using SynthCrate.Application.Feedback.Commands;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Feedback.Validators;

public class SubmitFeedbackValidator : AbstractValidator<SubmitFeedbackCommand>
{
    private const int MaxAttachments = 3;

    public SubmitFeedbackValidator(ICurrentUser currentUser, IR2Service r2)
    {
        // The template required the submitter to belong to a studio; SynthCrate has none (P2), so any signed-in
        // user may submit.
        RuleFor(x => x.Request.Type)
            .NotEmpty()
            .Must(v => Enum.TryParse<FeedbackType>(v, ignoreCase: true, out _))
            .WithMessage("Type must be BugReport, FeatureRequest, General, or SupportRequest.");

        // Listeners can only reach this endpoint via the Help menu's Contact Support flow —
        // Bug Report / Feature Request / General stay restricted to creators and staff.
        RuleFor(x => x.Request.Type)
            .Must(v => !string.Equals(currentUser.Role, "listener", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(v, "SupportRequest", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Listeners can only submit support requests.");

        RuleFor(x => x.Request.Title)
            .NotEmpty()
            .MaximumLength(150)
            .WithMessage("Title is required and must be at most 150 characters.");

        RuleFor(x => x.Request.Body)
            .NotEmpty()
            .MinimumLength(10)
            .MaximumLength(2000)
            .WithMessage("Description must be between 10 and 2000 characters.");

        RuleFor(x => x.Request.AttachmentUrls)
            .Must(urls => urls == null || urls.Count <= MaxAttachments)
            .WithMessage($"You can attach up to {MaxAttachments} files.");
        RuleForEach(x => x.Request.AttachmentUrls)
            .NotEmpty()
            .MaximumLength(2048)
            .Must(r2.IsR2Url)
            .WithMessage("AttachmentUrls must reference a valid storage URL.")
            .When(x => x.Request.AttachmentUrls is not null);
    }
}
