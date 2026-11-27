using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace SynthCrate.UnitTests.Helpers;

/// <summary>A driver exception with the SQLSTATE and message MySQL gives a duplicate key (error 1062).</summary>
public sealed class FakeDbException(string message, string sqlState) : DbException(message)
{
    public override string SqlState { get; } = sqlState;

    public static FakeDbException DuplicateEntry(string value, string qualifiedIndex) =>
        new($"Duplicate entry '{value}' for key '{qualifiedIndex}'", "23000");
}

/// <summary>
/// Makes SaveChanges throw once it is armed, the way a unique index rejects a write that passed the code check. Seed
/// the in-memory database first, then set <see cref="Armed"/>.
/// </summary>
public sealed class ThrowOnSaveInterceptor(Exception exception) : SaveChangesInterceptor
{
    public bool Armed { get; set; }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
        Armed ? throw exception : base.SavingChangesAsync(eventData, result, cancellationToken);

    public static FakeDbContext CreateContext(ThrowOnSaveInterceptor interceptor) =>
        new(new DbContextOptionsBuilder<FakeDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options);

    public static DbUpdateException DuplicateKey(string value, string qualifiedIndex) =>
        new("An error occurred while saving the entity changes.", FakeDbException.DuplicateEntry(value, qualifiedIndex));
}
