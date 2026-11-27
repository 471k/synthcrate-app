using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Platform.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Platform;

public class GetLiveTrafficSnapshotHandlerTests
{
    private readonly ITrafficPresenceReader _reader = Substitute.For<ITrafficPresenceReader>();

    private GetLiveTrafficSnapshotHandler CreateSut() => new(_reader);

    [Fact]
    public async Task Handle_MapsPresenceSnapshotFieldsOntoResponseOneToOne()
    {
        DateTime connectedAt = DateTime.UtcNow.AddMinutes(-2);
        TrafficPresenceSnapshot snapshot = new(
            TotalActive: 2,
            GuestCount: 1,
            RoleCounts: new Dictionary<string, int> { ["label_manager"] = 1 },
            Visitors:
            [
                new TrafficPresenceVisitor(
                    "visitor-1", "label_manager", "AL", "Tirana",
                    41.3275, 19.8187, "desktop", "Chrome", "/dashboard", connectedAt),
                new TrafficPresenceVisitor(
                    "visitor-2", null, null, null, null, null, "mobile", "Safari", "/discover", connectedAt),
            ]);
        _reader.ReadSnapshotAsync(Arg.Any<CancellationToken>()).Returns(snapshot);

        LiveTrafficSnapshotResponse result = await CreateSut().Handle(new GetLiveTrafficSnapshotQuery(), default);

        result.TotalActive.Should().Be(2);
        result.GuestCount.Should().Be(1);
        result.RoleCounts.Should().ContainKey("label_manager").WhoseValue.Should().Be(1);
        result.Visitors.Should().HaveCount(2);
        result.Visitors[0].VisitorId.Should().Be("visitor-1");
        result.Visitors[0].CountryCode.Should().Be("AL");
        result.Visitors[0].Latitude.Should().Be(41.3275);
        result.Visitors[0].Longitude.Should().Be(19.8187);
        result.Visitors[1].Role.Should().BeNull();
        result.Visitors[1].Latitude.Should().BeNull();
    }

    [Fact]
    public async Task Handle_NoActiveVisitors_ReturnsEmptySnapshot()
    {
        _reader.ReadSnapshotAsync(Arg.Any<CancellationToken>())
               .Returns(new TrafficPresenceSnapshot(0, 0, [], []));

        LiveTrafficSnapshotResponse result = await CreateSut().Handle(new GetLiveTrafficSnapshotQuery(), default);

        result.TotalActive.Should().Be(0);
        result.Visitors.Should().BeEmpty();
    }
}
