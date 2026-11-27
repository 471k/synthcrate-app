namespace SynthCrate.Contracts.Responses.Public;

public record ReviewResponse(
    Guid Id,
    string AuthorName,
    int Rating,
    string Body,
    DateTime CreatedAt,
    bool IsVerifiedBooking,
    string? OwnerResponse,
    DateTime? OwnerResponseAt);
