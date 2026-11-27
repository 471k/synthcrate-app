using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Reviews.Commands;

public record RespondToReviewCommand(Guid ReviewId, string Response) : IRequest;

public class RespondToReviewValidator : AbstractValidator<RespondToReviewCommand>
{
    public RespondToReviewValidator()
    {
        RuleFor(x => x.ReviewId).NotEmpty();
        RuleFor(x => x.Response)
            .NotEmpty().WithMessage("Response cannot be blank.")
            .MaximumLength(2000).WithMessage("Response must be 2000 characters or fewer.");
    }
}

/// <summary>
/// The reviewed creator answers a review of their profile or of one of their portfolio images. The template let the
/// studio owner answer any review in their studio; with no studios (P2) the answer belongs to the creator who owns the
/// reviewed artist (Artist.UserId), or an admin. Anyone else gets 404 (OwnershipGuard).
/// </summary>
public class RespondToReviewHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<RespondToReviewCommand>
{
    public async Task Handle(RespondToReviewCommand command, CancellationToken ct)
    {
        Domain.Entities.Review review = await db.Reviews
            .FirstOrDefaultAsync(r => r.Id == command.ReviewId, ct)
            ?? throw new NotFoundException(nameof(Domain.Entities.Review), command.ReviewId);

        Guid? artistId = review.ArtistId
            ?? await db.PortfolioImages
                .Where(pi => pi.Id == review.PortfolioImageId)
                .Select(pi => (Guid?)pi.ArtistId)
                .FirstOrDefaultAsync(ct);

        Artist? reviewed = artistId is null
            ? null
            : await db.Artists.FirstOrDefaultAsync(a => a.Id == artistId, ct);
        OwnershipGuard.EnsureOwned(reviewed, a => a.UserId, currentUser, nameof(Domain.Entities.Review), command.ReviewId);

        review.Respond(command.Response);
        await db.SaveChangesAsync(ct);
    }
}
