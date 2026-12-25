using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account.Queries;

/// <summary>D68 (SE6): the caller's own signed-in devices, this one first. The query takes no user id.</summary>
public record GetMySessionsQuery : IRequest<IReadOnlyList<MySessionResponse>>;

public class GetMySessionsHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<GetMySessionsQuery, IReadOnlyList<MySessionResponse>>
{
    public async Task<IReadOnlyList<MySessionResponse>> Handle(GetMySessionsQuery query, CancellationToken ct)
    {
        Guid userId = currentUser.UserId;
        Guid? current = currentUser.SessionId;
        DateTime now = clock.GetUtcNow().UtcDateTime;

        List<MySessionResponse> live = await db.UserSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.EndedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastUsedAt)
            .Select(s => new MySessionResponse(s.Id, s.DeviceLabel, s.CreatedAt, s.LastUsedAt, s.Id == current))
            .ToListAsync(ct);
        return live.OrderByDescending(s => s.IsCurrent).ToList();
    }
}

/// <summary>Nothing to check: the query has no input. Present because every endpoint has a validator.</summary>
public class GetMySessionsValidator : AbstractValidator<GetMySessionsQuery>;
