using FluentAssertions;
using SynthCrate.Application.ConductReports.Commands;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.ConductReports;

/// <summary>
/// Only the admin changes a conduct report's status. The template also let a studio owner resolve a
/// standard-severity report about their own studio; studios went with tenancy (P2). A caller who may not read the
/// report gets 404 (OwnershipGuard's rule); the reported creator may read it but never resolve it (403).
/// </summary>
public class UpdateConductReportStatusHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private UpdateConductReportStatusHandler CreateSut(ICurrentUser user) => new(_db, user);

    private async Task<ConductReport> SeedReport(ReportCategory category, Guid? artistId = null)
    {
        ConductReport report = ConductReport.ForArtist(
            artistId ?? Guid.NewGuid(), Guid.NewGuid(), "Reporter", category,
            "A detailed report body long enough to pass validation.");
        _db.ConductReports.Add(report);
        await _db.SaveChangesAsync();
        return report;
    }

    [Fact]
    public async Task Handle_AdminResolvingHighSeverity_Succeeds()
    {
        ConductReport report = await SeedReport(ReportCategory.SexualMisconduct);

        await CreateSut(FakeCurrentUser.Admin()).Handle(
            new UpdateConductReportStatusCommand(report.Id, ReportStatus.Resolved, "Investigated and resolved."),
            CancellationToken.None);

        _db.ConductReports.Single(r => r.Id == report.Id).Status.Should().Be(ReportStatus.Resolved);
    }

    [Fact]
    public async Task Handle_AdminResolvingStandardSeverity_Succeeds()
    {
        ConductReport report = await SeedReport(ReportCategory.Other);

        await CreateSut(FakeCurrentUser.Admin()).Handle(
            new UpdateConductReportStatusCommand(report.Id, ReportStatus.Dismissed, null),
            CancellationToken.None);

        _db.ConductReports.Single(r => r.Id == report.Id).Status.Should().Be(ReportStatus.Dismissed);
    }

    [Fact]
    public async Task Handle_LabelManager_ThrowsNotFound_AndLeavesTheReportOpen()
    {
        ConductReport report = await SeedReport(ReportCategory.PoorServiceQuality);

        Func<Task> act = () => CreateSut(FakeCurrentUser.Owner()).Handle(
            new UpdateConductReportStatusCommand(report.Id, ReportStatus.Resolved, null),
            CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        _db.ConductReports.Single(r => r.Id == report.Id).Status.Should().Be(ReportStatus.Open);
    }

    [Fact]
    public async Task Handle_ReportedCreator_CanReadButNotResolve_ThrowsForbidden()
    {
        Guid artistUserId = Guid.NewGuid();
        Artist artist = new() { UserId = artistUserId, FirstName = "A", LastName = "B", Email = "a@b.test" };
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();
        ConductReport report = await SeedReport(ReportCategory.PoorServiceQuality, artist.Id);

        Func<Task> act = () => CreateSut(new FakeCurrentUser(artistUserId, "creator")).Handle(
            new UpdateConductReportStatusCommand(report.Id, ReportStatus.Resolved, null),
            CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        _db.ConductReports.Single(r => r.Id == report.Id).Status.Should().Be(ReportStatus.Open);
    }

    [Fact]
    public async Task Handle_CreatorTheReportIsNotAbout_ThrowsNotFound()
    {
        ConductReport report = await SeedReport(ReportCategory.PoorServiceQuality);
        Artist someoneElse = new() { UserId = Guid.NewGuid(), FirstName = "C", LastName = "D", Email = "c@d.test" };
        _db.Artists.Add(someoneElse);
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut(new FakeCurrentUser(someoneElse.UserId!.Value, "creator")).Handle(
            new UpdateConductReportStatusCommand(report.Id, ReportStatus.Resolved, null),
            CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_ReportNotFound_ThrowsNotFoundException()
    {
        Func<Task> act = () => CreateSut(FakeCurrentUser.Admin()).Handle(
            new UpdateConductReportStatusCommand(Guid.NewGuid(), ReportStatus.Resolved, null),
            CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
