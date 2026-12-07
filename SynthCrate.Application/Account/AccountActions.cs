namespace SynthCrate.Application.Account;

/// <summary>
/// D51 (AS3, AS4): the account actions a confirmation is scoped to. A nonce or an emailed link issued for one action
/// confirms that action only. The values are the wire names (<c>POST /account/reauth/nonce { action }</c>).
/// </summary>
public static class AccountActions
{
    public const string DeleteAccount = "delete-account";
    public const string ChangeEmail = "change-email";
    public const string SetPassword = "set-password";

    public static readonly IReadOnlyList<string> All = [DeleteAccount, ChangeEmail, SetPassword];

    public static bool IsKnown(string? action) => action is not null && All.Contains(action);

    /// <summary>The app page an emailed link for the action opens (the token goes in <c>?confirm=</c>).</summary>
    public static string PagePath(string action) => action switch
    {
        DeleteAccount => "/account/delete",
        ChangeEmail => "/account/change-email",
        SetPassword => "/account/set-password",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown account action."),
    };

    public const string UnknownActionMessage = "Choose delete-account, change-email or set-password.";
}
