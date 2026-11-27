using System.Reflection;
using FluentAssertions;
using SynthCrate.Application.Traffic.Commands;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Traffic;

public class RecordTrafficEventHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private RecordTrafficEventHandler CreateSut() => new(_db);

    [Fact]
    public async Task Handle_PathOverTwoHundredChars_IsTruncated()
    {
        string longPath = "/" + new string('a', 250);
        var command = new RecordTrafficEventCommand(
            Guid.NewGuid(), null, null, longPath,
            Geo: null, IpHash: null, DeviceType: null, Browser: null, Os: null);

        await CreateSut().Handle(command, default);

        TrafficEvent saved = _db.TrafficEvents.Single();
        saved.Path.Length.Should().Be(200);
    }

    [Fact]
    public async Task Handle_GeoResultProvided_MapsEveryFieldOntoTheSavedEvent()
    {
        GeoIpResult geo = new(
            CountryCode: "AL", Country: "Albania", RegionCode: "11", Region: "Tirana County",
            City: "Tirana", PostalCode: "1001", ContinentCode: "EU", Continent: "Europe",
            Latitude: 41.3275, Longitude: 19.8187, AccuracyRadiusKm: 20, TimeZone: "Europe/Tirane",
            AsnNumber: 12345, AsnOrganization: "Example ISP");

        var command = new RecordTrafficEventCommand(
            Guid.NewGuid(), null, null, "/discover",
            Geo: geo, IpHash: "hash", DeviceType: "desktop", Browser: "Chrome", Os: "Windows");

        await CreateSut().Handle(command, default);

        TrafficEvent saved = _db.TrafficEvents.Single();
        saved.CountryCode.Should().Be("AL");
        saved.RegionCode.Should().Be("11");
        saved.PostalCode.Should().Be("1001");
        saved.ContinentCode.Should().Be("EU");
        saved.Continent.Should().Be("Europe");
        saved.Latitude.Should().Be(41.3275);
        saved.Longitude.Should().Be(19.8187);
        saved.AccuracyRadiusKm.Should().Be(20);
        saved.TimeZone.Should().Be("Europe/Tirane");
        saved.AsnNumber.Should().Be(12345);
        saved.AsnOrganization.Should().Be("Example ISP");
    }

    [Fact]
    public void TrafficEvent_HasNoIpAddressProperty_StructurallyEnforcedNotJustRuntime()
    {
        // A raw IP address must never be persisted (CLAUDE.md rule #3 / architecture.md §3.2).
        // Asserted via reflection so this fails loudly if anyone ever adds an IpAddress-shaped
        // property back to the entity, rather than relying on a human noticing in review.
        PropertyInfo[] properties = typeof(TrafficEvent).GetProperties(
            BindingFlags.Public | BindingFlags.Instance);

        properties.Should().NotContain(p =>
            p.Name.Contains("IpAddress", StringComparison.OrdinalIgnoreCase) ||
            (p.Name.Contains("Ip", StringComparison.OrdinalIgnoreCase) && p.Name != nameof(TrafficEvent.IpHash)));
    }
}
