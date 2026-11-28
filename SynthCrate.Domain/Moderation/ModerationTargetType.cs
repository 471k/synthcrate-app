namespace SynthCrate.Domain.Moderation;

/// <summary>What a report, decision or flag is about. CreatorProfile is the <c>Artist</c> row.</summary>
public enum ModerationTargetType
{
    Track,
    Release,
    CreatorProfile,
    Comment,
    Playlist,

    /// <summary>A report itself, for flags about its reporter (reporter abuse, P5.2). Never a report target.</summary>
    Report,
}
