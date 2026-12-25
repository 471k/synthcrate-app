using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Helpers;

public sealed record FakeCurrentUser(Guid UserId, string Role, string? Email = null) : ICurrentUser
{
    public bool IsAuthenticated => true;

    public Guid? SessionId { get; init; }

    public static FakeCurrentUser Artist() => new(Guid.NewGuid(), "creator");
    public static FakeCurrentUser Owner() => new(Guid.NewGuid(), "label_manager");
    public static FakeCurrentUser Client() => new(Guid.NewGuid(), "listener");
    public static FakeCurrentUser Admin() => new(Guid.NewGuid(), "admin");
}
