using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services.Social;

public sealed class SocialBioCheckerFactory(IEnumerable<ISocialBioChecker> checkers) : ISocialBioCheckerFactory
{
    private readonly Dictionary<SocialPlatform, ISocialBioChecker> _byPlatform =
        checkers.ToDictionary(c => c.Platform);

    public ISocialBioChecker GetChecker(SocialPlatform platform) =>
        _byPlatform.TryGetValue(platform, out ISocialBioChecker? checker)
            ? checker
            : throw new InvalidOperationException($"No ISocialBioChecker registered for {platform}.");
}
