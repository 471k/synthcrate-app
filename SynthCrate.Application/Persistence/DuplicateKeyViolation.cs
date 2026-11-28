using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace SynthCrate.Application.Persistence;

/// <summary>
/// Recognises a unique-index violation on one named index, so a handler can turn a lost race into the same error its
/// own pre-check returns instead of the generic 409 (or a 500). MySQL reports a duplicate key as error 1062 with
/// SQLSTATE 23000 and the message "Duplicate entry '…' for key '&lt;table&gt;.&lt;index&gt;'". The check reads only
/// <see cref="DbException"/>, so the Application layer stays free of the MySQL driver.
/// </summary>
public static class DuplicateKeyViolation
{
    private const string IntegrityConstraintViolation = "23000";

    public static bool IsOn(DbUpdateException exception, string indexName) =>
        exception.InnerException is DbException { SqlState: IntegrityConstraintViolation } dbException
        && dbException.Message.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase)
        && dbException.Message.Contains(indexName, StringComparison.OrdinalIgnoreCase);
}
