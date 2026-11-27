using FluentAssertions;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;

namespace SynthCrate.UnitTests.ConductReports;

/// <summary>
/// Readability: the admin always, the reported creator for reports about their own Artist row, nobody else. The
/// template's studio-owner read and studio-target reports went with tenancy (P2).
/// </summary>
public class ConductReportEntityTests
{
    private static ConductReport ReportAbout(Guid artistId) =>
        ConductReport.ForArtist(artistId, Guid.NewGuid(), "Some Listener",
            ReportCategory.Harassment, "This creator was verbally abusive in the comments.");

    [Fact]
    public void IsReadableBy_Admin_AlwaysTrue()
    {
        ConductReport report = ReportAbout(Guid.NewGuid());

        report.IsReadableBy(callerArtistId: null, role: "admin").Should().BeTrue();
    }

    [Fact]
    public void IsReadableBy_CreatorWhoIsTheTarget_True()
    {
        Guid artistId = Guid.NewGuid();
        ConductReport report = ReportAbout(artistId);

        report.IsReadableBy(callerArtistId: artistId, role: "creator").Should().BeTrue();
    }

    [Fact]
    public void IsReadableBy_DifferentCreator_False()
    {
        ConductReport report = ReportAbout(Guid.NewGuid());

        report.IsReadableBy(callerArtistId: Guid.NewGuid(), role: "creator").Should().BeFalse();
    }

    [Fact]
    public void IsReadableBy_CreatorWithNoArtistRow_False()
    {
        ConductReport report = ReportAbout(Guid.NewGuid());

        report.IsReadableBy(callerArtistId: null, role: "creator").Should().BeFalse();
    }

    [Fact]
    public void IsReadableBy_LabelManager_False()
    {
        Guid artistId = Guid.NewGuid();
        ConductReport report = ReportAbout(artistId);

        // Even carrying the target's artist id: the label manager branch is gone.
        report.IsReadableBy(callerArtistId: artistId, role: "label_manager").Should().BeFalse();
    }

    [Fact]
    public void IsReadableBy_Listener_AlwaysFalse()
    {
        // Decision: the reporter never gets a persistent read of their own filed reports.
        ConductReport report = ReportAbout(Guid.NewGuid());

        report.IsReadableBy(callerArtistId: null, role: "listener").Should().BeFalse();
    }

    [Fact]
    public void UpdateStatus_ToResolved_SetsResolvedAt()
    {
        ConductReport report = ReportAbout(Guid.NewGuid());

        report.UpdateStatus(ReportStatus.Resolved, "Handled.");

        report.Status.Should().Be(ReportStatus.Resolved);
        report.ResolutionNote.Should().Be("Handled.");
        report.ResolvedAt.Should().NotBeNull();
    }

    [Fact]
    public void UpdateStatus_ToReviewing_ClearsResolvedAt()
    {
        ConductReport report = ReportAbout(Guid.NewGuid());
        report.UpdateStatus(ReportStatus.Resolved, "Handled.");

        report.UpdateStatus(ReportStatus.Reviewing, null);

        report.Status.Should().Be(ReportStatus.Reviewing);
        report.ResolvedAt.Should().BeNull();
    }
}
