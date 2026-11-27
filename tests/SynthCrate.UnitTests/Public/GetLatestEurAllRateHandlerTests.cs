using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Public;

public class GetLatestEurAllRateHandlerTests
{
    private readonly IExchangeRateProvider _rates = Substitute.For<IExchangeRateProvider>();

    [Fact]
    public async Task Handle_NoRateStored_ReturnsNull()
    {
        _rates.GetLatestAsync("EUR", "ALL", Arg.Any<CancellationToken>()).Returns((ExchangeRateSnapshot?)null);

        ExchangeRateResponse? result = await new GetLatestEurAllRateHandler(_rates).Handle(new GetLatestEurAllRateQuery(), default);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_RateStored_MapsItWithAnIsoDate()
    {
        _rates.GetLatestAsync("EUR", "ALL", Arg.Any<CancellationToken>())
            .Returns(new ExchangeRateSnapshot(90.74m, new DateOnly(2026, 10, 23), "BoA-Fix", IsStale: true));

        ExchangeRateResponse? result = await new GetLatestEurAllRateHandler(_rates).Handle(new GetLatestEurAllRateQuery(), default);

        result.Should().Be(new ExchangeRateResponse(90.74m, "2026-10-23", "BoA-Fix", IsStale: true));
    }
}
