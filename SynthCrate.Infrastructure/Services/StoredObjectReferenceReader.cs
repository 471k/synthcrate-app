using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services;

/// <summary>Every stored-object key some row points at, and how the stored values were read.</summary>
/// <param name="Keys">The referenced keys. A key is protected when it is in this set.</param>
/// <param name="ValuesRead">Non-empty stored values read across all sources.</param>
/// <param name="ValuesOnNoKnownAddress">Values that matched none of the bucket's known addresses: external
/// links or an address the bucket was served from that nobody recorded. They
/// still protect the key their URL path names; the count is reported so an unknown address shows up.</param>
public sealed record StoredObjectReferences(
    IReadOnlySet<string> Keys, int ValuesRead, int ValuesOnNoKnownAddress)
{
    public bool IsReferenced(string objectKey) => Keys.Contains(objectKey);
}

/// <summary>
/// The one place that answers "is this stored object referenced by anything?" for the orphaned-object
/// sweep (docs/claude/overnight-prompt-orphaned-object-cleanup-2026-11-15.md, Phase 1).
///
/// In the template its sources were the 11 columns of a Phase 0 table, found as a superset over every string
/// column of the model minus the ones that cannot hold a reference. The extraction (2026-11-25) deleted the
/// tattoo record, design revision, appointment attachment, intake form and consent form columns with their
/// entities, and UX5 (2026-11-28) the portfolio image column with the template portfolio; the rest keep their
/// numbers. A new column that stores an object's address
/// MUST be added here, or the sweep will treat its objects as orphans; StoredObjectReferenceReaderTests
/// has one test per source.
///
/// Rules, each one a way the sweep could otherwise delete a live file:
/// - **Every key is checked against every column.** IsR2Url is a host check only, so any validated URL
///   column can hold any object under any owner prefix (Phase 0 §3.2); the prefix never says which column to ask.
/// - **Soft-deleted rows count.** A soft-deleted row still points at its object and can be restored, so
///   every soft-delete-filtered read below is IgnoreQueryFilters() WITHOUT a DeletedAt predicate — the
///   deliberate exception to the 14 Nov rule. (The template's filters also carried a tenant half that would have
///   matched nothing under a job; it went in P2, the soft-delete half remains.)
/// - **Matched on the key, never on one address form.** A value yields the key behind any known address
///   AND the path after its host, so a URL on an address nobody recorded still protects its object.
///   Extra candidates can only protect more, never less.
/// - **A source that cannot be read throws.** Nothing here catches; a failed read must abort the run,
///   never read as "nothing references it".
/// </summary>
public class StoredObjectReferenceReader(IAppDbContext db, IR2Service r2)
{
    public async Task<StoredObjectReferences> ReadAsync(CancellationToken ct)
    {
        List<string> values = [];

        // 1. (removed) The portfolio image URL column: the template portfolio was deleted (UX5, 2026-11-28). Objects under its
        //    prefix are no longer protected; the run report's "Before you deploy this branch" section covers that.

        // Sources 6 and 11 take NO IgnoreQueryFilters() because FeedbackReport and Studio have no query filter at
        // all (AppDbContext: "No HasQueryFilter" on the first; Studio has no entity block). That absence is
        // load-bearing: if a filter is ever added to one of them, this read can miss rows and every object they
        // reference looks orphaned. Add the bypass here in the same change.

        // 5. (removed) ConductReport.AttachmentUrls: the conduct report became ContentReport in risk-areas P5, which
        //    holds text and URLs only (F16), so it references no stored object.

        // 6. FeedbackReport.AttachmentUrls — JSON list; no tenant filter on this entity.
        foreach (List<string> urls in await db.FeedbackReports
                     .Select(f => f.AttachmentUrls).ToListAsync(ct))
            values.AddRange(urls);

        // 9, 10 and 13. Artist.ProfileImageUrl / AvatarUrl / HeaderImageUrl (13 is new in D16; 11 is Studio). The profile
        //    photo and header image are written by the profile image upload (D16, keys under images/creators/);
        //    AvatarUrl is never written (CP1) but is read anyway until its column is dropped.
        var artistImages = await db.Artists.IgnoreQueryFilters()
            .Where(a => a.ProfileImageUrl != null || a.AvatarUrl != null || a.HeaderImageUrl != null)
            .Select(a => new { a.ProfileImageUrl, a.AvatarUrl, a.HeaderImageUrl }).ToListAsync(ct);
        foreach (var a in artistImages)
        {
            if (a.ProfileImageUrl is not null) values.Add(a.ProfileImageUrl);
            if (a.AvatarUrl is not null) values.Add(a.AvatarUrl);
            if (a.HeaderImageUrl is not null) values.Add(a.HeaderImageUrl);
        }

        // 12. Track.OriginalObjectKey (risk-areas P3): bare keys under audio/original/. Soft-deleted tracks protect
        //     their originals too. IgnoreQueryFilters: approved usage (architecture.md).
        values.AddRange((await db.Tracks.IgnoreQueryFilters()
            .Where(t => t.OriginalObjectKey != null).Select(t => t.OriginalObjectKey).ToListAsync(ct))!);

        // 15. Track.PreviewObjectKey (PD140): bare keys under audio/preview/. They live in the private audio bucket, which
        //     this sweep never lists; in Development and Testing that bucket may be the public one (PB1), and then the
        //     preview must not look orphaned. Soft-deleted tracks protect theirs too. IgnoreQueryFilters: approved usage.
        values.AddRange((await db.Tracks.IgnoreQueryFilters()
            .Where(t => t.PreviewObjectKey != null).Select(t => t.PreviewObjectKey).ToListAsync(ct))!);

        // 14. Release.CoverObjectKey (D18): bare keys under images/releases/. Soft-deleted releases protect their covers
        //     too, as source 12 does. IgnoreQueryFilters: approved usage (architecture.md).
        values.AddRange((await db.Releases.IgnoreQueryFilters()
            .Where(r => r.CoverObjectKey != null).Select(r => r.CoverObjectKey).ToListAsync(ct))!);

        // 11. Studio.CoverImageUrl — never written today; Studio has no tenant filter.
        values.AddRange((await db.Studios
            .Where(s => s.CoverImageUrl != null).Select(s => s.CoverImageUrl).ToListAsync(ct))!);

        HashSet<string> keys = new(StringComparer.Ordinal);
        int read = 0;
        int onNoKnownAddress = 0;
        foreach (string value in values)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            read++;
            if (!r2.IsR2Url(value)) onNoKnownAddress++;
            foreach (string key in CandidateKeys(value, r2)) keys.Add(key);
        }

        return new StoredObjectReferences(keys, read, onNoKnownAddress);
    }

    /// <summary>
    /// Every key a stored value might name: the key behind a known address, the path after the host of
    /// any absolute http(s) URL, and the value itself when it is not a URL at all (a bare key).
    ///
    /// The path-after-host candidate is load-bearing, not just generous. TryGetObjectKey returns everything
    /// after the address, query string included, so "https://media.example.com/{ownerId}/portfolio/x.jpg?v=2"
    /// yields "{ownerId}/portfolio/x.jpg?v=2", which matches no key. The path candidate stops at '?' and '#'
    /// and yields "{ownerId}/portfolio/x.jpg", which is what protects that object. Do not remove it.
    ///
    /// Not decoded (accepted residual risk, Desktop 18 Nov): a leading-slash relative path ("/{ownerId}/...")
    /// or a protocol-relative URL ("//host/{ownerId}/..."). Unreachable today, because the remaining URL columns
    /// are validated by IsR2Url (a known address); the one column that accepted any link went with the template
    /// portfolio (UX5). CandidateKeys_DecodableShapes pins this; relaxing a validator must revisit it.
    /// </summary>
    internal static IEnumerable<string> CandidateKeys(string value, IR2Service r2)
    {
        string trimmed = value.Trim();

        string? known = r2.TryGetObjectKey(trimmed);
        if (!string.IsNullOrEmpty(known)) yield return known;

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            // The raw text after "scheme://host[:port]/", up to any query or fragment: keys are stored
            // unescaped (R2Service.GetPublicUrl concatenates), so Uri.AbsolutePath's escaping is avoided.
            int hostStart = trimmed.IndexOf("://", StringComparison.Ordinal) + 3;
            int pathStart = trimmed.IndexOf('/', hostStart);
            if (pathStart >= 0)
            {
                string path = trimmed[(pathStart + 1)..];
                int end = path.IndexOfAny(['?', '#']);
                if (end >= 0) path = path[..end];
                if (path.Length > 0) yield return path;
            }
        }
        else
        {
            yield return trimmed;
        }
    }
}
