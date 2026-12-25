namespace SynthCrate.Domain.Enums;

/// <summary>Why a sign-in session ended (D68, SE1 to SE7). Stored as its name.</summary>
public enum SessionEndReason
{
    /// <summary>The person signed out on that device.</summary>
    SignedOut,

    /// <summary>The person signed that device out from another one ("Your devices").</summary>
    SignedOutElsewhere,

    /// <summary>The password was changed on another device.</summary>
    PasswordChanged,

    /// <summary>The password was reset with an emailed link.</summary>
    PasswordReset,

    /// <summary>A verified Google or Apple sign-in took over an account whose email was never confirmed (SE7).</summary>
    AccountTakenOver,

    /// <summary>The account was blocked.</summary>
    AccountBlocked,

    /// <summary>A replaced token was used again after its grace period: it may have been copied (SE2).</summary>
    TokenReused,

    /// <summary>A newer sign-in went over the limit per account (SE3).</summary>
    TooManySessions,
}
