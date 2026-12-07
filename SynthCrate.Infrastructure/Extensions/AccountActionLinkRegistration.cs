using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.Application.Account;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.Infrastructure.Extensions;

/// <summary>
/// Wires the account confirmations of D51 (AS3, AS4, AS10). Separate from AddInfrastructure because the signing-key
/// rule depends on the environment (AC1), like AddAudioStorage:
/// <list type="bullet">
/// <item><c>AccountActionLink:Key</c> set and usable (base64, 32+ bytes): that key.</item>
/// <item>Set but not usable: the app refuses to start, in every environment (a configuration mistake).</item>
/// <item>Not set, in Development or the test environment: a key generated for this process, with one Warning at
/// startup; links stop working when the process restarts.</item>
/// <item>Not set anywhere else (Production, staging): the app refuses to start.</item>
/// </list>
/// The key comes from the environment or Vault only (<c>AccountActionLink__Key</c>), never from source.
/// </summary>
public static class AccountActionLinkRegistration
{
    internal const string MissingKeyMessage =
        "AccountActionLink:Key must be set outside Development and Testing (base64, at least 32 bytes; environment " +
        "variable AccountActionLink__Key, or Vault). It signs the confirmation links emailed to accounts without a " +
        "password. See docs/claude/backend.md.";

    internal const string UnusableKeyMessage =
        "AccountActionLink:Key is set but isn't usable: it must be base64 and decode to at least 32 bytes.";

    public const string EphemeralKeyWarning =
        "AccountActionLink:Key is not set: using a key generated for this process. Emailed account-confirmation " +
        "links stop working when the API restarts. Local use only.";

    /// <summary>The signing key for these options and this environment. Throws (startup refusal, AC1) as the summary above says.</summary>
    public static AccountActionLinkKey ResolveKey(AccountActionLinkOptions options, IHostEnvironment environment)
    {
        byte[]? configured = options.KeyBytes();
        if (configured is not null) return new AccountActionLinkKey(configured, Ephemeral: false);
        if (options.IsSet) throw new InvalidOperationException(UnusableKeyMessage);
        if (AudioProcessingRegistration.UsesDevGateway(environment))
            return new AccountActionLinkKey(RandomNumberGenerator.GetBytes(32), Ephemeral: true);
        throw new InvalidOperationException(MissingKeyMessage);
    }

    public static IServiceCollection AddAccountActionLinks(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        AccountActionLinkOptions options =
            configuration.GetSection(AccountActionLinkOptions.SectionName).Get<AccountActionLinkOptions>() ?? new AccountActionLinkOptions();
        services.AddSingleton(ResolveKey(options, environment));
        services.AddSingleton<IReauthProofStore, RedisReauthProofStore>();
        services.AddScoped<IReauthProofService, ReauthProofService>();
        services.AddScoped<IAccountProofVerifier, AccountProofVerifier>();
        return services;
    }
}
