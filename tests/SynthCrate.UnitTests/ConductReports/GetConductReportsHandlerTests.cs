using FluentAssertions;
using SynthCrate.Application.ConductReports.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.ConductReports;

public class GetConductReportsHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private GetConductReportsHandler CreateSut() => new(_db);

    private Artist SeedArtist(string firstName)
    {
        Artist artist = new() { UserId = Guid.NewGuid(), FirstName = firstName, LastName = "Kola", Email = $"{Guid.NewGuid():N}@test.local" };
        _db.Artists.Add(artist);
        return artist;
    }

    [Fact]
    public async Task Handle_ReturnsEveryReport_WithFullReporterIdentityAndArtistName()
    {
        Artist a = SeedArtist("Ana");
        Artist b = SeedArtist("Besa");

        Guid reporterUserId = Guid.NewGuid();
        _db.ConductReports.Add(ConductReport.ForArtist(
            a.Id, reporterUserId, "Jane Doe", ReportCategory.Scam,
            "The admin read should see this report about the first creator."));
        _db.ConductReports.Add(ConductReport.ForArtist(
            b.Id, Guid.NewGuid(), "John Roe", ReportCategory.Other,
            "The admin read should also see this report about the second creator."));
        await _db.SaveChangesAsync();

        List<ConductReportResponse> result = await CreateSut().Handle(new GetConductReportsQuery(), CancellationToken.None);

        result.Should().HaveCount(2);
        result.Should().Contain(r => r.ReporterUserId == reporterUserId && r.ReporterName == "Jane Doe"
                                     && r.ArtistId == a.Id && r.ArtistName == "Ana Kola");
    }

    [Fact]
    public async Task Handle_FiltersByCategoryAndArtistId()
    {
        Artist a = SeedArtist("Ana");
        Artist b = SeedArtist("Besa");

        ConductReport match = ConductReport.ForArtist(
            a.Id, Guid.NewGuid(), "A", ReportCategory.SexualMisconduct,
            "This is the one matching both filters in this test.");
        ConductReport wrongCategory = ConductReport.ForArtist(
            a.Id, Guid.NewGuid(), "B", ReportCategory.Other,
            "This has the right creator but the wrong category value.");
        ConductReport wrongArtist = ConductReport.ForArtist(
            b.Id, Guid.NewGuid(), "C", ReportCategory.SexualMisconduct,
            "This has the right category but the wrong creator.");
        _db.ConductReports.AddRange(match, wrongCategory, wrongArtist);
        await _db.SaveChangesAsync();

        List<ConductReportResponse> result = await CreateSut().Handle(
            new GetConductReportsQuery(Category: "SexualMisconduct", ArtistId: a.Id), CancellationToken.None);

        result.Should().ContainSingle(r => r.Id == match.Id);
    }
}
