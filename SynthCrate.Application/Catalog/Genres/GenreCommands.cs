using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Catalog.Genres;

/// <summary>What the admin genre commands share (D50): the name rules and their messages.</summary>
internal static class GenreNames
{
    public const string RequiredMessage = "Give the genre a name.";
    public const string TooLongMessage = "A genre name can have at most 100 characters.";
    public const string NoSlugMessage = "Give the genre a name with letters or numbers in it.";
    public const string ParentMustBeFamilyMessage = "Choose an existing genre as the parent. A sub-genre can't have sub-genres of its own.";

    public static bool IsPresent(string? name) => !string.IsNullOrWhiteSpace(name);

    public static bool Fits(string? name) => (name ?? string.Empty).Trim().Length <= Genre.NameMaxLength;

    /// <summary>
    /// 409 when a sibling already has the name, case ignored: families are unique among families, sub-genres within
    /// their family (the same sub-genre name may exist under two families, GS4).
    /// </summary>
    public static async Task EnsureFreeAsync(IAppDbContext db, string name, Genre? family, Guid? exceptId, CancellationToken ct)
    {
        Guid? parentId = family?.Id;
        string lowered = name.ToLowerInvariant();
        bool taken = await db.Genres.AsNoTracking()
            .AnyAsync(g => g.ParentGenreId == parentId && g.Id != exceptId && g.Name.ToLower() == lowered, ct);
        if (!taken) return;
        throw new ConflictException(family is null
            ? $"There is already a genre called \"{name}\"."
            : $"{family.Name} already has a sub-genre called \"{name}\".");
    }
}

// ── Create ───────────────────────────────────────────────────────────────────

/// <summary>
/// Admin: a new family, or a sub-genre of one (D50, GS1). The slug is made from the name here and never changes
/// (GS3); a sub-genre's starts with its family's (GS4). Audited: <c>NewId</c> is set by the handler.
/// </summary>
public record CreateGenreCommand(CreateGenreRequest Request) : IRequest<AdminGenreResponse>, IAuditableCommand
{
    public Guid NewId { get; set; }
    public string? NewSlug { get; set; }
    public string AuditAction => "genre.created";
    public string AuditTargetType => nameof(Genre);
    public Guid AuditTargetId => NewId;
}

public class CreateGenreHandler(IAppDbContext db) : IRequestHandler<CreateGenreCommand, AdminGenreResponse>
{
    public async Task<AdminGenreResponse> Handle(CreateGenreCommand command, CancellationToken ct)
    {
        string name = command.Request.Name.Trim();
        Genre? family = null;
        if (command.Request.ParentGenreId is Guid parentId)
        {
            family = await db.Genres.AsNoTracking().FirstOrDefaultAsync(g => g.Id == parentId, ct);
            if (family is null || !family.IsFamily) throw new BusinessRuleViolationException(GenreNames.ParentMustBeFamilyMessage);
        }
        await GenreNames.EnsureFreeAsync(db, name, family, exceptId: null, ct);

        string slug = family is null ? GenreSlug.From(name) : GenreSlug.ForSubGenre(family.Slug, name);
        if (slug.Length == 0) throw new BusinessRuleViolationException(GenreNames.NoSlugMessage);
        HashSet<string> taken = (await db.Genres.AsNoTracking().Select(g => g.Slug).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

        Genre genre = new(name, GenreSlug.Unique(slug, taken), family?.Id);
        db.Genres.Add(genre);
        await db.SaveChangesAsync(ct);

        command.NewId = genre.Id;
        command.NewSlug = genre.Slug;
        return AdminGenres.Map(genre, trackCount: 0, visibleTrackCount: 0);
    }
}

public class CreateGenreValidator : AbstractValidator<CreateGenreCommand>
{
    public CreateGenreValidator()
    {
        RuleFor(x => x.Request.Name).Must(GenreNames.IsPresent).WithMessage(GenreNames.RequiredMessage);
        RuleFor(x => x.Request.Name).Must(GenreNames.Fits).WithMessage(GenreNames.TooLongMessage);
        RuleFor(x => x.Request.ParentGenreId).NotEqual(Guid.Empty).When(x => x.Request.ParentGenreId is not null);
    }
}

// ── Rename, switch off, switch on ────────────────────────────────────────────

/// <summary>
/// Admin: renames a genre or switches it off or on (D50, GS2). The slug stays (GS3), so the genre page keeps its
/// address; tracks that have a switched-off genre keep it. There is no delete. Audited.
/// </summary>
public record UpdateGenreCommand(Guid Id, UpdateGenreRequest Request) : IRequest<AdminGenreResponse>, IAuditableCommand
{
    public bool Renamed { get; set; }
    public string AuditAction => "genre.updated";
    public string AuditTargetType => nameof(Genre);
    public Guid AuditTargetId => Id;
}

public class UpdateGenreHandler(IAppDbContext db) : IRequestHandler<UpdateGenreCommand, AdminGenreResponse>
{
    public async Task<AdminGenreResponse> Handle(UpdateGenreCommand command, CancellationToken ct)
    {
        Genre genre = await db.Genres.FirstOrDefaultAsync(g => g.Id == command.Id, ct)
            ?? throw new NotFoundException(nameof(Genre), command.Id);
        string name = command.Request.Name.Trim();
        if (!string.Equals(name, genre.Name, StringComparison.Ordinal))
        {
            Genre? family = genre.ParentGenreId is Guid parentId
                ? await db.Genres.AsNoTracking().FirstOrDefaultAsync(g => g.Id == parentId, ct)
                : null;
            await GenreNames.EnsureFreeAsync(db, name, family, exceptId: genre.Id, ct);
            genre.Rename(name);
            command.Renamed = true;
        }
        genre.SetActive(command.Request.IsActive);
        await db.SaveChangesAsync(ct);
        return await AdminGenres.MapWithCountsAsync(db, genre, ct);
    }
}

public class UpdateGenreValidator : AbstractValidator<UpdateGenreCommand>
{
    public UpdateGenreValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Request.Name).Must(GenreNames.IsPresent).WithMessage(GenreNames.RequiredMessage);
        RuleFor(x => x.Request.Name).Must(GenreNames.Fits).WithMessage(GenreNames.TooLongMessage);
    }
}
