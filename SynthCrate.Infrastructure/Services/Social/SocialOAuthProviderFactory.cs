using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services.Social;

public sealed class SocialOAuthProviderFactory(IEnumerable<ISocialOAuthProvider> providers)
    : ISocialOAuthProviderFactory
{
    private readonly Dictionary<SocialPlatform, ISocialOAuthProvider> _byPlatform =
        providers.ToDictionary(p => p.Platform);

    public ISocialOAuthProvider GetProvider(SocialPlatform platform) =>
        _byPlatform.TryGetValue(platform, out ISocialOAuthProvider? provider)
            ? provider
            : throw new InvalidOperationException($"No ISocialOAuthProvider registered for {platform}.");
}
