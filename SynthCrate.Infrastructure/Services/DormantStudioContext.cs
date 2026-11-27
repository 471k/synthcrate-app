using Microsoft.EntityFrameworkCore;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.Infrastructure.Services;

/// <summary>See <see cref="IDormantStudioContext"/>. Resolved once per scope and cached.</summary>
public class DormantStudioContext(AppDbContext db, ICurrentUser currentUser) : IDormantStudioContext
{
    private Guid? _studioId;

    public async Task<Guid> GetStudioIdAsync(CancellationToken ct = default)
    {
        if (_studioId is Guid cached) return cached;

        string? email = currentUser.IsAuthenticated ? currentUser.Email : null;
        Guid studioId = string.IsNullOrWhiteSpace(email)
            ? Guid.Empty
            : await db.Studios.AsNoTracking()
                .Where(s => s.OwnerEmail == email)
                .Select(s => s.Id)
                .FirstOrDefaultAsync(ct);

        _studioId = studioId;
        return studioId;
    }
}
