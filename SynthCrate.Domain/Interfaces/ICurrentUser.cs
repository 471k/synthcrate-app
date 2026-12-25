namespace SynthCrate.Domain.Interfaces;

public interface ICurrentUser
{
    Guid UserId { get; }
    string Role { get; }
    string? Email { get; }
    bool IsAuthenticated { get; }

    /// <summary>D68 (SE4): the session the access token belongs to. Null for a token issued before sessions existed.</summary>
    Guid? SessionId { get; }

}
