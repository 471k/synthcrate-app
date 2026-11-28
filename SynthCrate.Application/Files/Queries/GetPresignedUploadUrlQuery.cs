using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Files.Queries;

// IQuotaCheckedCommand on a query, not just a command — PlanLimitBehavior's pipeline
// registration (Program.cs) is generic over IRequest<TResponse>, not command-only, and this
// is the best real-time enforcement available for storage (see StorageReconciliationJob's
// doc comment): it stops a studio already over quota per yesterday's reconciliation from
// minting further upload URLs, even though the reconciliation itself is up to ~24h stale.
public record GetPresignedUploadUrlQuery(PresignUploadRequest Request)
    : IRequest<PresignUploadResponse>, IQuotaCheckedCommand
{
    public QuotaType QuotaType => QuotaType.StorageBytes;
}

/// <summary>
/// Keys are "{userId}/{folder}/{file}": the caller's own user id, never a client-chosen top folder. The template
/// prefixed the caller's studio; SynthCrate has none (P2), and the user id keeps "a caller writes only under their own
/// prefix" true. The orphan sweep and StoredObjectReferenceReader match keys globally and never rely on the prefix
/// (the sweep reads the first segment for its report only).
/// </summary>
public class GetPresignedUploadUrlHandler(IR2Service r2, ICurrentUser currentUser, IAppDbContext db)
    : IRequestHandler<GetPresignedUploadUrlQuery, PresignUploadResponse>
{
    // Content types allowed by GetPresignedUploadUrlValidator — the file name extension is
    // derived from the validated ContentType, never trusted from a client-supplied file name.
    private static readonly Dictionary<string, string> ExtensionsByContentType = new()
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
        ["application/pdf"] = "pdf",
    };

    public async Task<PresignUploadResponse> Handle(
        GetPresignedUploadUrlQuery query, CancellationToken ct)
    {
        // A suspended creator cannot upload (Decisions Log 2026-11-27; CatalogOwnershipGuard). Callers without a
        // creator profile are unaffected.
        Artist? callersArtist = await db.Artists.AsNoTracking().FirstOrDefaultAsync(a => a.UserId == currentUser.UserId, ct);
        if (callersArtist is not null)
            CatalogOwnershipGuard.EnsureNotSuspended(callersArtist, currentUser);

        string folderPrefix = GetFolderPrefix(query.Request.ObjectKey);
        string extension = ExtensionsByContentType[query.Request.ContentType];
        string fileName = $"{Guid.NewGuid():N}.{extension}";
        string scopedKey = string.IsNullOrEmpty(folderPrefix)
            ? $"{currentUser.UserId}/{fileName}"
            : $"{currentUser.UserId}/{folderPrefix}/{fileName}";

        (string uploadUrl, string publicUrl) =
            await r2.GeneratePresignedUploadUrlAsync(scopedKey, query.Request.ContentType, ct);
        return new PresignUploadResponse(uploadUrl, publicUrl);
    }

    // Only the client-supplied folder/purpose prefix (e.g. "designs/{designId}") is kept — the
    // file name itself is always server-generated, closing the same-owner overwrite/collision
    // risk a fully client-chosen key allowed (Finding 6).
    private static string GetFolderPrefix(string objectKey)
    {
        string trimmed = objectKey.Trim('/');
        int lastSlash = trimmed.LastIndexOf('/');
        return lastSlash < 0 ? string.Empty : trimmed[..lastSlash];
    }
}
