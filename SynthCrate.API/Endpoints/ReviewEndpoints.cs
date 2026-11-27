using MediatR;
using SynthCrate.Application.Reviews.Commands;
using SynthCrate.Contracts.Requests;

namespace SynthCrate.API.Endpoints;

public static class ReviewEndpoints
{
    public static void MapReviewEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/reviews");

        // The reviewed creator answers (the handler checks ownership through OwnershipGuard). The template routed
        // this to the studio owner (LabelManagerOnly); studios went with tenancy (P2).
        group.MapPost("{reviewId:guid}/respond", RespondToReview)
             .RequireAuthorization("CreatorAndAbove");
    }

    private static async Task<IResult> RespondToReview(
        Guid reviewId,
        RespondToReviewRequest request,
        ISender mediator,
        CancellationToken ct)
    {
        await mediator.Send(new RespondToReviewCommand(reviewId, request.Response), ct);
        return Results.NoContent();
    }
}
