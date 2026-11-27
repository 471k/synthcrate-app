namespace SynthCrate.Application.Referrals;

/// <summary>The one place a referral share link is built, from App:BaseUrl (IAppSettings.BaseUrl).</summary>
public static class ReferralLinks
{
    public static string ShareUrl(string baseUrl, string code) => $"{baseUrl.TrimEnd('/')}/register?ref={code}";
}
