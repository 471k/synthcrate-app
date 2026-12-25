namespace SynthCrate.Domain.Interfaces;

/// <summary>D68 (SE6): the device a request comes from, as the account page names it. Never an IP address or a place.</summary>
public interface IClientDevice
{
    /// <summary>"Firefox on Windows"; null outside a request or when the browser says nothing usable.</summary>
    string? Label { get; }
}
