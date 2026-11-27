using MediatR;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Common.Behaviors;

/// <summary>
/// Logs auditable commands (those implementing IAuditableCommand) to the structured
/// audit log — but only AFTER the handler (and its own SaveChangesAsync) completes
/// without throwing. A command that fails validation or throws mid-handler must not
/// produce a misleading "this happened" audit row. Registered after PlanLimitBehavior
/// in Program.cs, mirroring that behavior's exact shape.
/// </summary>
public class AuditLogBehavior<TRequest, TResponse>(
    IAppDbContext db,
    ICurrentUser currentUser)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken ct)
    {
        TResponse response = await next(ct);

        if (request is IAuditableCommand auditable)
        {
            string actorRole = currentUser.Role;

            AuditLogEntry entry = AuditLogEntry.Create(
                actorUserId: currentUser.UserId,
                actorRole: actorRole,
                action: auditable.AuditAction,
                targetType: auditable.AuditTargetType,
                targetId: auditable.AuditTargetId,
                metadata: AuditMetadataBuilder.Build(request));

            db.AuditLogEntries.Add(entry);
            await db.SaveChangesAsync(ct);
        }

        return response;
    }
}
