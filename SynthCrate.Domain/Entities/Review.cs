namespace SynthCrate.Domain.Entities;

public class Review
{
    private Review() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid? ArtistId { get; private set; }
    public Guid? PortfolioImageId { get; private set; }
    public Guid AuthorUserId { get; private set; }
    public string AuthorName { get; private set; } = "";
    public int Rating { get; private set; }
    public string Body { get; private set; } = "";
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public string? OwnerResponse { get; private set; }
    public DateTime? OwnerResponseAt { get; private set; }

    /// <summary>No production path files an artist review since the appointment gate went (P1); kept for the
    /// retained reads and their tests. One review per author per artist (unique index).</summary>
    public static Review ForArtist(
        Guid artistId, Guid authorUserId, string authorName, int rating, string body)
    {
        Review review = new()
        {
            ArtistId = artistId,
            AuthorUserId = authorUserId,
            AuthorName = authorName,
            Rating = rating,
            Body = body.Trim(),
        };
        review.Validate();
        return review;
    }

    public static Review ForPortfolioImage(
        Guid imageId, Guid authorUserId, string authorName, int rating, string body)
    {
        Review review = new()
        {
            PortfolioImageId = imageId,
            AuthorUserId = authorUserId,
            AuthorName = authorName,
            Rating = rating,
            Body = body.Trim(),
        };
        review.Validate();
        return review;
    }

    /// <summary>The label a review shows once its author's account is deleted (placeholder wording, F1/L1).</summary>
    public const string DeletedAuthorName = "Deleted account";

    /// <summary>
    /// The author deleted their account: the review stays (it is part of the reviewed page's record) and keeps its
    /// author id, but no longer shows their name (risk-areas P1.7).
    /// </summary>
    public void AnonymiseAuthor() => AuthorName = DeletedAuthorName;

    public void Respond(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
            throw new ArgumentException("Owner response cannot be blank.", nameof(response));

        OwnerResponse = response.Trim();
        OwnerResponseAt = DateTime.UtcNow;
    }

    private void Validate()
    {
        int targets = (ArtistId.HasValue ? 1 : 0)
                    + (PortfolioImageId.HasValue ? 1 : 0);

        if (targets != 1)
            throw new InvalidOperationException(
                "A Review must target exactly one of ArtistId or PortfolioImageId.");
    }
}
