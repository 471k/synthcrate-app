namespace SynthCrate.Domain.Moderation;

/// <summary>What a report, decision or flag is about. CreatorProfile is the <c>Artist</c> row.</summary>
public enum ModerationTargetType
{
    Track,
    Release,
    CreatorProfile,
    Comment,
    Playlist,
}
