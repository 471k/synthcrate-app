using SynthCrate.Domain.Interfaces;
using NSubstitute;
using FluentAssertions;
using SynthCrate.Application.PromoCodes.Commands;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.PromoCodes;

public class DeletePromoCodeHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly Guid _studioId = Guid.NewGuid();

    private DeletePromoCodeHandler CreateSut() => new(_db, StudioContext(_studioId));

    private IDormantStudioContext StudioContext(Guid studioId)
    {
        IDormantStudioContext context = Substitute.For<IDormantStudioContext>();
        context.GetStudioIdAsync(Arg.Any<CancellationToken>()).Returns(studioId);
        return context;
    }


    [Fact]
    public async Task Handle_ExistingCode_SoftDeletes()
    {
        PromoCode existing = new() { StudioId = _studioId, Code = "GONE", AmountFixed = 10m, IsActive = true };
        _db.PromoCodes.Add(existing);
        await _db.SaveChangesAsync();

        await CreateSut().Handle(new DeletePromoCodeCommand(existing.Id), default);

        _db.PromoCodes.Single(p => p.Id == existing.Id).DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Handle_AnotherStudiosCode_ThrowsNotFound_AndLeavesItAlone()
    {
        // The tenant filter used to scope this; with it gone (P2) the handler scopes to the caller's studio itself.
        PromoCode other = new() { StudioId = Guid.NewGuid(), Code = "THEIRS", AmountFixed = 10m, IsActive = true };
        _db.PromoCodes.Add(other);
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().Handle(new DeletePromoCodeCommand(other.Id), default);

        await act.Should().ThrowAsync<NotFoundException>();
        _db.PromoCodes.Single(p => p.Id == other.Id).DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task Handle_UnknownId_ThrowsNotFoundException()
    {
        Func<Task> act = () => CreateSut().Handle(new DeletePromoCodeCommand(Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
