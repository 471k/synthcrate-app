using SynthCrate.Domain.Interfaces;
using NSubstitute;
using FluentAssertions;
using SynthCrate.Application.PromoCodes.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.PromoCodes;

public class GetPromoCodesHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly Guid _studioId = Guid.NewGuid();

    private GetPromoCodesHandler CreateSut() => new(_db, StudioContext(_studioId));

    private IDormantStudioContext StudioContext(Guid studioId)
    {
        IDormantStudioContext context = Substitute.For<IDormantStudioContext>();
        context.GetStudioIdAsync(Arg.Any<CancellationToken>()).Returns(studioId);
        return context;
    }


    [Fact]
    public async Task Handle_ActiveAndInactiveCodes_ReturnsActiveFirst()
    {
        _db.PromoCodes.Add(new PromoCode { StudioId = _studioId, Code = "INACTIVE", AmountFixed = 5m, IsActive = false });
        _db.PromoCodes.Add(new PromoCode { StudioId = _studioId, Code = "ACTIVE", AmountFixed = 5m, IsActive = true });
        _db.PromoCodes.Add(new PromoCode { StudioId = Guid.NewGuid(), Code = "OTHER-STUDIO", AmountFixed = 5m, IsActive = true });
        await _db.SaveChangesAsync();

        List<PromoCodeResponse> result = await CreateSut().Handle(new GetPromoCodesQuery(), default);

        result.Should().HaveCount(2);
        result[0].IsActive.Should().BeTrue();
    }
}
