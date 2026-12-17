namespace SynthCrate.Domain.Exceptions;

/// <summary>
/// D60 (PD143, PD149): previews are switched off (<c>Preview:Enabled</c> false). Answered as 404 like any missing preview,
/// with the code <c>PREVIEWS_OFF</c>, so the player hides every play control for the session instead of one at a time.
/// </summary>
public class PreviewsOffException() : NotFoundException("Preview", "any");
