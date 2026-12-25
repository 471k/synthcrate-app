namespace SynthCrate.Domain.Interfaces;

/// <summary>D68: the network address a request comes from, only ever as a hash. The address itself is never handed out.</summary>
public interface IClientAddress
{
    /// <summary>A SHA-256 of the client's address, in hex; the same constant for every request without one.</summary>
    string Hash { get; }
}
