namespace SynthCrate.Application.Auth;

/// <summary>
/// The demo accounts DataSeeder creates behind Seeding:Enabled, one per role, and the only accounts the local dev
/// sign-in (DevSignInCommand) can sign in as. They exist only where seeding ran, which is never a real database
/// (see Program.cs), so the dev sign-in has nothing to sign in as anywhere else.
/// </summary>
public static class DevAccounts
{
    public const string AdminUserId = "dddd0000-0000-0000-0000-000000000000";
    public const string ListenerUserId = "dddd0000-0000-0000-0000-000000000001";
    public const string CreatorUserId = "dddd0000-0000-0000-0000-000000000002";

    public const string AdminEmail = "admin@synthcrate.test";
    public const string ListenerEmail = "listener@synthcrate.test";
    public const string CreatorEmail = "creator@synthcrate.test";

    /// <summary>Role name to demo account email. label_manager is dormant, so it has no demo account.</summary>
    public static readonly IReadOnlyDictionary<string, string> EmailByRole = new Dictionary<string, string>
    {
        ["listener"] = ListenerEmail,
        ["creator"] = CreatorEmail,
        ["admin"] = AdminEmail,
    };
}
