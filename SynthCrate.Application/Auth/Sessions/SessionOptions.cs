namespace SynthCrate.Application.Auth.Sessions;

/// <summary>Configuration section <c>Sessions</c> (D68).</summary>
public class SessionOptions
{
    public const string SectionName = "Sessions";

    /// <summary>How long an ended or expired session's row is kept (F1: a placeholder until Legal decides).</summary>
    public int KeepEndedDays { get; set; } = 30;
}
