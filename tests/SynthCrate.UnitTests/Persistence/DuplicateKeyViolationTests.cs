using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Persistence;

public class DuplicateKeyViolationTests
{
    [Fact]
    public void IsOn_DuplicateEntryOnTheNamedIndex_IsTrue()
    {
        DbUpdateException ex = ThrowOnSaveInterceptor.DuplicateKey("ana-kola", "artists.ix_artists_slug");

        DuplicateKeyViolation.IsOn(ex, "ix_artists_slug").Should().BeTrue();
    }

    [Fact]
    public void IsOn_UnqualifiedIndexNameInTheMessage_IsTrue()
    {
        // MySQL before 8.0.19 names the key without its table.
        DbUpdateException ex = ThrowOnSaveInterceptor.DuplicateKey("ana-kola", "ix_artists_slug");

        DuplicateKeyViolation.IsOn(ex, "ix_artists_slug").Should().BeTrue();
    }

    [Fact]
    public void IsOn_DuplicateEntryOnAnotherIndex_IsFalse()
    {
        DbUpdateException ex = ThrowOnSaveInterceptor.DuplicateKey("some-user", "artists.ix_artists_user_id");

        DuplicateKeyViolation.IsOn(ex, "ix_artists_slug").Should().BeFalse();
    }

    [Fact]
    public void IsOn_OtherIntegrityViolation_IsFalse()
    {
        // A foreign-key failure shares SQLSTATE 23000 but is not a duplicate key.
        DbUpdateException ex = new("save failed", new FakeDbException(
            "Cannot add or update a child row: a foreign key constraint fails (ix_artists_slug)", "23000"));

        DuplicateKeyViolation.IsOn(ex, "ix_artists_slug").Should().BeFalse();
    }

    [Fact]
    public void IsOn_OtherSqlState_IsFalse()
    {
        DbUpdateException ex = new("save failed",
            new FakeDbException("Duplicate entry 'x' for key 'artists.ix_artists_slug'", "HY000"));

        DuplicateKeyViolation.IsOn(ex, "ix_artists_slug").Should().BeFalse();
    }

    [Fact]
    public void IsOn_NoDriverException_IsFalse()
    {
        DbUpdateException ex = new("save failed", new InvalidOperationException("Duplicate entry ix_artists_slug"));

        DuplicateKeyViolation.IsOn(ex, "ix_artists_slug").Should().BeFalse();
    }
}
