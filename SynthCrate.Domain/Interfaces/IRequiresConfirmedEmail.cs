namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// Marks a command that only an account with a confirmed email may send (D68, PD191): starting and completing an upload,
/// and publishing. Checked by ConfirmedEmailBehavior, in the MediatR pipeline, before the handler. Anything else that can
/// make a track public must carry it too.
/// </summary>
public interface IRequiresConfirmedEmail;
