using SynthCrate.Domain.Enums;

namespace SynthCrate.Domain.Entities;

/// <summary>
/// One sign-in on one device (D68, SE1). The refresh token is kept only as a SHA-256 hash: nothing in this row signs
/// anybody in. No IP address, no place and no raw user agent (SE6). <c>UserId</c> has no foreign key, as
/// <see cref="UserOnboardingState"/>'s: deleting an account removes its rows by hand.
/// </summary>
public class UserSession
{
    public const int TokenHashLength = 64;
    public const int DeviceLabelMaxLength = 100;

    private UserSession() { }

    /// <summary>The session's id. It is in the refresh token and in the access token (<c>sid</c>), so it is not a secret.</summary>
    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>SHA-256 (hex) of the refresh token that renews this session.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>The hash the last renewal replaced: it still renews for a minute (SE2), and is reuse after that.</summary>
    public string? PreviousTokenHash { get; private set; }

    /// <summary>When <see cref="TokenHash"/> was issued.</summary>
    public DateTime RotatedAt { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime LastUsedAt { get; private set; }

    /// <summary>Moves with every renewal (SE3).</summary>
    public DateTime ExpiresAt { get; private set; }

    public DateTime? EndedAt { get; private set; }

    public SessionEndReason? EndReason { get; private set; }

    /// <summary>"Firefox on Windows", or null when the browser says nothing usable.</summary>
    public string? DeviceLabel { get; private set; }

    public static UserSession Start(
        Guid id, Guid userId, string tokenHash, string? deviceLabel, DateTime now, TimeSpan lifetime) => new()
        {
            Id = id,
            UserId = userId,
            TokenHash = tokenHash,
            RotatedAt = now,
            CreatedAt = now,
            LastUsedAt = now,
            ExpiresAt = now + lifetime,
            DeviceLabel = deviceLabel,
        };

    public bool IsLive(DateTime now) => EndedAt is null && ExpiresAt > now;
}
