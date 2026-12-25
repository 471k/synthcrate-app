using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.Tracks.Commands;

// ── Save a track's provenance ────────────────────────────────────────────────

/// <summary>
/// The owner (or an admin) declares how a track was made and, as the owner, accepts the current attestation
/// (risk-areas P2.2). Another creator gets 404; a suspended owner 403. Audited on every save, so an edit to a
/// published track's provenance is on record; every save is also appended to the provenance history.
/// An admin who is not the owner can correct the details but never attests on the creator's behalf: the existing
/// attestation is kept, and a track the creator never attested stays unpublishable until they do.
/// </summary>
public record SaveTrackProvenanceCommand(Guid TrackId, SaveTrackProvenanceRequest Request)
    : IRequest<CreatorTrackProvenanceResponse>, IAuditableCommand
{
    public string AuditAction => "track.provenance_saved";
    public string AuditTargetType => nameof(Track);
    public Guid AuditTargetId => TrackId;
}

public class SaveTrackProvenanceHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<SaveTrackProvenanceCommand, CreatorTrackProvenanceResponse>
{
    public const string StaleAttestationMessage =
        "The attestation wording has changed. Read the current wording and accept it again.";

    public async Task<CreatorTrackProvenanceResponse> Handle(SaveTrackProvenanceCommand command, CancellationToken ct)
    {
        SaveTrackProvenanceRequest req = command.Request;
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, command.TrackId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(track.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(track, currentUser); // PD75

        AiGenerator generator = await db.AiGenerators.FirstOrDefaultAsync(g => g.Id == req.GeneratorId, ct)
            ?? throw new BusinessRuleViolationException("That AI generator isn't on the list.");
        if (!generator.IsActive)
            throw new BusinessRuleViolationException("That AI generator is no longer on the list. Choose another, or \"Other\".");

        AttestationWording current = await ProvenanceQueries.CurrentWordingAsync(db, ct);
        if (req.AttestationVersion != current.Version)
            throw new BusinessRuleViolationException(StaleAttestationMessage);

        DateTime now = clock.GetUtcNow().UtcDateTime;
        await db.TrackProvenances.FirstOrDefaultAsync(p => p.TrackId == track.Id, ct); // attaches to track.Provenance
        TrackProvenance provenance = track.EnsureProvenance(now);
        provenance.Declare(new ProvenanceDetails(
            generator.Id, generator.IsOther, req.GeneratorVersion, req.OtherGeneratorName,
            ProvenanceParsing.Parts(req.Parts),
            req.GeneratorPlan,
            Enum.Parse<DownloadChannel>(req.DownloadChannel),
            req.DisclosureText), now);

        bool callerIsOwner = track.Artist.UserId == currentUser.UserId;
        if (callerIsOwner) provenance.Attest(current.Version, currentUser.UserId, now);

        db.TrackProvenanceHistory.Add(provenance.Snapshot(now));
        await db.SaveChangesAsync(ct);

        return new CreatorTrackProvenanceResponse(
            track.Id,
            ProvenanceText.ToResponse(provenance, generator.Name),
            ProvenanceText.ToResponse(current),
            provenance.AttestationVersion == current.Version && provenance.AttestedAt is not null);
    }
}

public class SaveTrackProvenanceValidator : AbstractValidator<SaveTrackProvenanceCommand>
{
    public SaveTrackProvenanceValidator()
    {
        RuleFor(x => x.TrackId).NotEmpty();
        RuleFor(x => x.Request.GeneratorId).NotEmpty().WithMessage("Choose the AI generator you used.");
        RuleFor(x => x.Request.GeneratorVersion).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Request.OtherGeneratorName).MaximumLength(100);
        RuleFor(x => x.Request.GeneratorPlan)
            .NotEmpty().WithMessage(ProvenanceRules.GeneratorPlanRequiredMessage)
            .MaximumLength(ProvenanceRules.GeneratorPlanMaxLength);
        RuleFor(x => x.Request.DownloadChannel)
            .Must(ProvenanceParsing.IsName<DownloadChannel>)
            .WithMessage(ProvenanceRules.DownloadChannelRequiredMessage);
        RuleFor(x => x.Request.Parts)
            .Must(ProvenanceParsing.HasEachPartOnce)
            .WithMessage(ProvenanceParsing.EachPartOnceMessage);
        RuleForEach(x => x.Request.Parts).ChildRules(part =>
            part.RuleFor(p => p.ToolName).MaximumLength(ProvenanceRules.ToolNameMaxLength));
        // PV2: the same rules, and messages, as TrackProvenance.Declare, once the five parts are well formed.
        RuleFor(x => x.Request.Parts)
            .Custom((parts, context) =>
            {
                foreach (string problem in ProvenanceRules.Problems(ProvenanceParsing.Parts(parts)))
                    context.AddFailure("Request.Parts", problem);
            })
            .When(x => ProvenanceParsing.HasEachPartOnce(x.Request.Parts));
        RuleFor(x => x.Request.DisclosureText).MaximumLength(1000);
        RuleFor(x => x.Request.AttestationVersion).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Request.Attested).Equal(true).WithMessage("Accept the attestation to save.");
    }
}

public static class ProvenanceParsing
{
    public const string EachPartOnceMessage =
        "Say how each part was made: composition, lyrics, vocals, instruments, and mixing and mastering, once each.";

    /// <summary>An enum value by its name only (no numbers), as the API takes them.</summary>
    public static bool IsName<TEnum>(string? value) where TEnum : struct, Enum =>
        value is not null && !int.TryParse(value, out _) && Enum.TryParse<TEnum>(value, out _);

    /// <summary>Exactly the five parts, each once, with a known origin.</summary>
    public static bool HasEachPartOnce(IReadOnlyList<ProvenancePartRequest>? parts) =>
        parts is not null
        && parts.Count == Enum.GetValues<ProvenancePart>().Length
        && parts.All(p => p is not null && IsName<ProvenancePart>(p.Part) && IsName<PartOrigin>(p.Origin))
        && parts.Select(p => p.Part).Distinct().Count() == parts.Count;

    /// <summary>The request's parts as the domain's; call only after <see cref="HasEachPartOnce"/>.</summary>
    public static ProvenanceParts Parts(IReadOnlyList<ProvenancePartRequest> parts) =>
        ProvenanceParts.From(parts.ToDictionary(
            p => Enum.Parse<ProvenancePart>(p.Part),
            p => new PartDeclaration(Enum.Parse<PartOrigin>(p.Origin), p.ToolName)));
}

// ── Publish a track ──────────────────────────────────────────────────────────

/// <summary>
/// Publishes a processed track (risk-areas P2.2): blocked without complete provenance attested at a known wording
/// version. Publishing a track also publishes its release while that is still a draft, so a single goes live in
/// one step. Owner or admin; another creator gets 404; a suspended owner 403.
/// </summary>
public record PublishTrackCommand(Guid TrackId) : IRequest<CreatorTrackResponse>, IAuditableCommand, IRequiresConfirmedEmail
{
    public string AuditAction => "track.published";
    public string AuditTargetType => nameof(Track);
    public Guid AuditTargetId => TrackId;
}

public class PublishTrackHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<PublishTrackCommand, CreatorTrackResponse>
{
    public async Task<CreatorTrackResponse> Handle(PublishTrackCommand command, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, command.TrackId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(track.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(track, currentUser); // PD75
        await db.TrackProvenances.FirstOrDefaultAsync(p => p.TrackId == track.Id, ct);

        HashSet<int> known = (await db.AttestationWordings.Select(w => w.Version).ToListAsync(ct)).ToHashSet();
        DateTime now = clock.GetUtcNow().UtcDateTime;
        track.Publish(now, known);
        if (track.Release.Status == ReleaseStatus.Draft) track.Release.Publish(now);
        // Risk-areas P5.1: when work goes public, the creator's name is screened against the protected names.
        await SynthCrate.Application.Moderation.ProtectedNameScreen.ScreenCreatorAsync(db, track.Artist, now, ct);

        await db.SaveChangesAsync(ct);
        return CreatorCatalogMapping.Map(track);
    }
}

public class PublishTrackValidator : AbstractValidator<PublishTrackCommand>
{
    public PublishTrackValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

// ── Admin: generators and attestation wordings ───────────────────────────────

public record CreateAiGeneratorCommand(CreateAiGeneratorRequest Request) : IRequest<AdminAiGeneratorResponse>, IAuditableCommand
{
    private readonly Guid _id = Guid.NewGuid();
    public Guid NewId => _id;
    public string AuditAction => "ai_generator.created";
    public string AuditTargetType => nameof(AiGenerator);
    public Guid AuditTargetId => _id;
}

public class CreateAiGeneratorHandler(IAppDbContext db) : IRequestHandler<CreateAiGeneratorCommand, AdminAiGeneratorResponse>
{
    public async Task<AdminAiGeneratorResponse> Handle(CreateAiGeneratorCommand command, CancellationToken ct)
    {
        string name = command.Request.Name.Trim();
        string slug = Seo.SlugGenerator.Generate(name);
        if (slug.Length == 0 || await db.AiGenerators.AnyAsync(g => g.Slug == slug, ct))
            throw new ConflictException("A generator with that name is already on the list.");
        AiGenerator generator = new(name, slug, command.Request.SortOrder) { Id = command.NewId };
        db.AiGenerators.Add(generator);
        await db.SaveChangesAsync(ct);
        return ProvenanceQueries.ToAdmin(generator);
    }
}

public class CreateAiGeneratorValidator : AbstractValidator<CreateAiGeneratorCommand>
{
    public CreateAiGeneratorValidator()
    {
        RuleFor(x => x.Request.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Request.SortOrder).InclusiveBetween(0, 10_000);
    }
}

public record UpdateAiGeneratorCommand(Guid Id, UpdateAiGeneratorRequest Request) : IRequest<AdminAiGeneratorResponse>, IAuditableCommand
{
    public string AuditAction => "ai_generator.updated";
    public string AuditTargetType => nameof(AiGenerator);
    public Guid AuditTargetId => Id;
}

public class UpdateAiGeneratorHandler(IAppDbContext db) : IRequestHandler<UpdateAiGeneratorCommand, AdminAiGeneratorResponse>
{
    public async Task<AdminAiGeneratorResponse> Handle(UpdateAiGeneratorCommand command, CancellationToken ct)
    {
        AiGenerator generator = await db.AiGenerators.FirstOrDefaultAsync(g => g.Id == command.Id, ct)
            ?? throw new NotFoundException(nameof(AiGenerator), command.Id);
        if (generator.IsOther && !command.Request.IsActive)
            throw new BusinessRuleViolationException("\"Other\" must stay on the list so every tool can be declared.");
        generator.Update(command.Request.Name, command.Request.IsActive, command.Request.SortOrder);
        await db.SaveChangesAsync(ct);
        return ProvenanceQueries.ToAdmin(generator);
    }
}

public class UpdateAiGeneratorValidator : AbstractValidator<UpdateAiGeneratorCommand>
{
    public UpdateAiGeneratorValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Request.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Request.SortOrder).InclusiveBetween(0, 10_000);
    }
}

/// <summary>
/// A new attestation wording version (admin). It becomes current at once: creators re-accept it on their next
/// provenance save; tracks already published keep the version they accepted (Track.Publish checks only that the
/// version is on record).
/// </summary>
public record CreateAttestationWordingCommand(CreateAttestationWordingRequest Request)
    : IRequest<AttestationWordingResponse>, IAuditableCommand
{
    public string AuditAction => "attestation_wording.created";
    public string AuditTargetType => nameof(AttestationWording);
    public Guid AuditTargetId => Guid.Empty; // versions are numbered, not Guid-keyed; the version is in the metadata
}

public class CreateAttestationWordingHandler(IAppDbContext db, TimeProvider clock)
    : IRequestHandler<CreateAttestationWordingCommand, AttestationWordingResponse>
{
    public async Task<AttestationWordingResponse> Handle(CreateAttestationWordingCommand command, CancellationToken ct)
    {
        int next = (await db.AttestationWordings.MaxAsync(w => (int?)w.Version, ct) ?? -1) + 1;
        AttestationWording wording = new(next, command.Request.Text.Trim(), isPlaceholder: false, clock.GetUtcNow().UtcDateTime);
        db.AttestationWordings.Add(wording);
        await db.SaveChangesAsync(ct);
        return ProvenanceText.ToResponse(wording);
    }
}

public class CreateAttestationWordingValidator : AbstractValidator<CreateAttestationWordingCommand>
{
    public CreateAttestationWordingValidator() => RuleFor(x => x.Request.Text).NotEmpty().MaximumLength(4000);
}
