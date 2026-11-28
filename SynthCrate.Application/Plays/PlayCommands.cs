using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Plays;

namespace SynthCrate.Application.Plays;

internal static class PlayGate
{
    public const string NotConfiguredMessage = "Play counting is not available right now.";

    /// <summary>Off (the default until the staging load test) answers 404, the convention for a switched-off feature.</summary>
    public static (byte[] TokenKey, PlayClient Client) Open(PlayOptions options, IPlayClientContext clientContext)
    {
        if (!options.IngestionEnabled) throw new NotFoundException("Play ingestion", "disabled");
        PlayClient? client = clientContext.Describe();
        if (string.IsNullOrWhiteSpace(options.TokenKey) || client is null)
            throw new ServiceUnavailableException(NotConfiguredMessage);
        return (Convert.FromBase64String(options.TokenKey), client);
    }
}

// ── Start ────────────────────────────────────────────────────────────────────

/// <summary>
/// Step 1 of a play (risk-areas P4.1, design choice D11a). Anonymous. The track must be publicly visible (else 404,
/// nothing recorded). **No database write**: the answer is a signed, expiring token binding the track, the issue time,
/// the device hash and a token id.
/// </summary>
public record StartPlayCommand(Guid TrackId, PlaySource Source) : IRequest<StartPlayResponse>;

public class StartPlayHandler(
    IAppDbContext db, IPlayClientContext clientContext, IOptions<PlayOptions> options, TimeProvider clock)
    : IRequestHandler<StartPlayCommand, StartPlayResponse>
{
    public async Task<StartPlayResponse> Handle(StartPlayCommand command, CancellationToken ct)
    {
        PlayOptions opts = options.Value;
        (byte[] key, PlayClient client) = PlayGate.Open(opts, clientContext);
        bool visible = await db.Tracks.AsNoTracking().WherePubliclyVisible().AnyAsync(t => t.Id == command.TrackId, ct);
        if (!visible) throw new NotFoundException(nameof(Track), command.TrackId);

        DateTime now = clock.GetUtcNow().UtcDateTime;
        string token = PlayTokens.Issue(new PlayTokenClaims(command.TrackId, now, client.DeviceHash, Guid.NewGuid(), command.Source), key);
        return new StartPlayResponse(token, now.AddSeconds(opts.TokenTtlSeconds));
    }
}

public class StartPlayValidator : AbstractValidator<StartPlayCommand>
{
    public StartPlayValidator()
    {
        RuleFor(x => x.TrackId).NotEmpty();
        RuleFor(x => x.Source).IsInEnum();
    }
}

// ── Complete ─────────────────────────────────────────────────────────────────

/// <summary>
/// Step 2 (risk-areas P4.1). Verifies the token's signature and expiry, enforces single use in Redis, and writes
/// exactly one <see cref="PlayEvent"/>, or nothing for a replay of an event already recorded. Ingestion-time
/// exclusions: <c>TokenReplay</c>, <c>ImplausibleTiming</c> (the server's elapsed time is shorter than the claimed
/// listening time), <c>BelowThreshold</c>. No counter is incremented here; the sweep and aggregation do the rest.
/// A unique-key race on <c>(ClientEventId, TrackId)</c> is "already recorded", never a 500.
/// </summary>
public record CompletePlayCommand(string PlayToken, int ListenedMs, Guid ClientEventId) : IRequest<Unit>;

public class CompletePlayHandler(
    IAppDbContext db,
    IPlayClientContext clientContext,
    IPlayTokenReplayStore replayStore,
    ICurrentUser currentUser,
    IOptions<PlayOptions> options,
    TimeProvider clock) : IRequestHandler<CompletePlayCommand, Unit>
{
    public const string ClientEventIndexName = "ix_play_events_client_event_id_track_id";
    public const string InvalidTokenMessage = "This play could not be verified. Start the play again.";

    public async Task<Unit> Handle(CompletePlayCommand command, CancellationToken ct)
    {
        PlayOptions opts = options.Value;
        (byte[] key, PlayClient client) = PlayGate.Open(opts, clientContext);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        TimeSpan ttl = TimeSpan.FromSeconds(opts.TokenTtlSeconds);

        PlayTokenClaims claims = PlayTokens.Verify(command.PlayToken, key, now, ttl)
            ?? throw new BusinessRuleViolationException(InvalidTokenMessage);

        Track track = await db.Tracks.AsNoTracking().WherePubliclyVisible()
            .FirstOrDefaultAsync(t => t.Id == claims.TrackId, ct)
            ?? throw new NotFoundException(nameof(Track), claims.TrackId);

        PlayExclusionReason? reason;
        if (!await replayStore.TryConsumeAsync(claims.TokenId, ttl, ct))
        {
            bool alreadyRecorded = await db.PlayEvents.AnyAsync(
                e => e.ClientEventId == command.ClientEventId && e.TrackId == claims.TrackId, ct);
            if (alreadyRecorded) return Unit.Value;
            reason = PlayExclusionReason.TokenReplay;
        }
        else if ((now - claims.IssuedAtUtc).TotalMilliseconds + opts.TimingToleranceSeconds * 1000.0 < command.ListenedMs)
        {
            reason = PlayExclusionReason.ImplausibleTiming;
        }
        else if (command.ListenedMs < opts.MinListenSeconds * 1000)
        {
            reason = PlayExclusionReason.BelowThreshold;
        }
        else
        {
            reason = null;
        }

        db.PlayEvents.Add(new PlayEvent(
            claims.TrackId,
            currentUser.IsAuthenticated ? currentUser.UserId : null,
            claims.DeviceHash,
            client.IpPrefixHash,
            client.PepperVersion,
            client.UaClass,
            claims.Source,
            command.ListenedMs,
            track.DurationMs,
            claims.IssuedAtUtc,
            now,
            command.ClientEventId,
            reason));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (DuplicateKeyViolation.IsOn(ex, ClientEventIndexName))
        {
            // The same client event was recorded by a concurrent request: already recorded.
        }
        return Unit.Value;
    }
}

public class CompletePlayValidator : AbstractValidator<CompletePlayCommand>
{
    public CompletePlayValidator()
    {
        RuleFor(x => x.PlayToken).NotEmpty().MaximumLength(512);
        RuleFor(x => x.ListenedMs).InclusiveBetween(0, 24 * 60 * 60 * 1000);
        RuleFor(x => x.ClientEventId).NotEmpty();
    }
}
