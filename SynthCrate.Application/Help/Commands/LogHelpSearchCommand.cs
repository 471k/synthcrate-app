using MediatR;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Help.Commands;

public record LogHelpSearchCommand(LogHelpSearchRequest Request) : IRequest;

public class LogHelpSearchHandler(
    IAppDbContext db,
    ICurrentUser user)
    : IRequestHandler<LogHelpSearchCommand>
{
    public async Task Handle(LogHelpSearchCommand command, CancellationToken ct)
    {
        HelpSearchLog log = HelpSearchLog.Create(
            userId: user.UserId,
            role: user.Role,
            query: command.Request.Query,
            resultCount: command.Request.ResultCount);

        db.HelpSearchLogs.Add(log);
        await db.SaveChangesAsync(ct);
    }
}
