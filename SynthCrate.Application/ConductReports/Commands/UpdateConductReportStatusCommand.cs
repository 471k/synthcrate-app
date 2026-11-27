using FluentValidation;
using MediatR;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.ConductReports.Commands;

public record UpdateConductReportStatusCommand(Guid ReportId, ReportStatus Status, string? ResolutionNote)
    : IRequest, IAuditableCommand
{
    public string AuditAction => AuditActions.ConductReportStatusUpdated;
    public string AuditTargetType => AuditTargetTypes.ConductReport;
    public Guid AuditTargetId => ReportId;
}

public class UpdateConductReportStatusValidator : AbstractValidator<UpdateConductReportStatusCommand>
{
    public UpdateConductReportStatusValidator()
    {
        RuleFor(x => x.ResolutionNote).MaximumLength(2000);
    }
}

public class UpdateConductReportStatusHandler(
    IAppDbContext db, ICurrentUser user)
    : IRequestHandler<UpdateConductReportStatusCommand>
{
    public async Task Handle(UpdateConductReportStatusCommand command, CancellationToken ct)
    {
        ConductReport report = await ConductReportAuthorizationGuard.LoadReadableReportAsync(
            db, command.ReportId, user, ct);

        ConductReportAuthorizationGuard.EnsureCanChangeStatus(report, user);

        report.UpdateStatus(command.Status, command.ResolutionNote);
        await db.SaveChangesAsync(ct);
    }
}
