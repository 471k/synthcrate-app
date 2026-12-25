namespace SynthCrate.Application.Auth.SignIn;

/// <summary>Configuration section <c>SignInAttempts</c> (D68, SE10): how many wrong passwords an account takes.</summary>
public class SignInAttemptOptions
{
    public const string SectionName = "SignInAttempts";

    /// <summary>Wrong passwords for one account from one address, within <see cref="AddressWindowMinutes"/>.</summary>
    public int PerAddress { get; set; } = 5;

    public int AddressWindowMinutes { get; set; } = 15;

    /// <summary>Wrong passwords for one account from anywhere, within <see cref="AccountWindowMinutes"/>.</summary>
    public int PerAccount { get; set; } = 20;

    public int AccountWindowMinutes { get; set; } = 60;

    /// <summary>The owner is told at most once in this many hours.</summary>
    public int NoticeHours { get; set; } = 24;
}
