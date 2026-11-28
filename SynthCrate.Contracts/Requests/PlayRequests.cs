namespace SynthCrate.Contracts.Requests;

/// <summary>Start a play (risk-areas P4.1). <c>Source</c> is Web (default), Embed or Api.</summary>
public record StartPlayRequest(Guid TrackId, string? Source = null);

/// <summary>Complete a play: the token from start, how long was listened to, and a client-made id for the event.</summary>
public record CompletePlayRequest(string PlayToken, int ListenedMs, Guid ClientEventId);

/// <summary>Admin: add a publicly visible track to the staff picks.</summary>
public record AddStaffPickRequest(string TrackSlug);
