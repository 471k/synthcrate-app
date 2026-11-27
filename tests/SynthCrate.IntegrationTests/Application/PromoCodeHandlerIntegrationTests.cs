using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.PromoCodes.Commands;
using SynthCrate.Application.PromoCodes.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

[Collection("Database")]
public class PromoCodeHandlerIntegrationTests(DatabaseFixture fixture)
{
    // ── CreatePromoCode ──────────────────────────────────────────────────────────

    [Fact]
    public async Task CreatePromoCode_FixedAmount_PersistsToDatabase()
    {
        Guid tenantId = Guid.NewGuid();
        CreatePromoCodeRequest req = new("SAVE20", 20m, null, true);

        PromoCodeResponse result = await RunCreateHandler(tenantId, req);

        await using AppDbContext verify = fixture.CreateDbContext();
        bool exists = await verify.PromoCodes.AnyAsync(p => p.Id == result.Id);
        exists.Should().BeTrue();
    }

    [Fact]
    public async Task GetPromoCode_AnotherStudiosCode_ThrowsNotFound()
    {
        // The template proved this with the tenant query filter; with it gone (P2) the handler scopes explicitly.
        Guid tenantA = Guid.NewGuid();
        Guid tenantB = Guid.NewGuid();
        Guid codeAId = await SeedCode(tenantA, "A20", 20m, null, true);

        await using AppDbContext db = fixture.CreateDbContext();
        Func<Task> act = () => new GetPromoCodeHandler(db, StudioContext(tenantB)).Handle(new GetPromoCodeQuery(codeAId), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ── UpdatePromoCode ──────────────────────────────────────────────────────────

    [Fact]
    public async Task UpdatePromoCode_ValidRequest_PersistsChanges()
    {
        Guid tenantId = Guid.NewGuid();
        Guid codeId = await SeedCode(tenantId, "ORIGINAL", 20m, null, false);

        await using AppDbContext db = fixture.CreateDbContext();
        UpdatePromoCodeHandler handler = new(db, StudioContext(tenantId));
        await handler.Handle(new UpdatePromoCodeCommand(codeId, new("UPDATED", null, 15m, true)), default);

        await using AppDbContext verify = fixture.CreateDbContext();
        PromoCode? code = await verify.PromoCodes.FindAsync(codeId);
        code!.Code.Should().Be("UPDATED");
        code.AmountFixed.Should().BeNull();
        code.AmountPercent.Should().Be(15m);
        code.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task UpdatePromoCode_NonExistentId_ThrowsNotFoundException()
    {
        Guid tenantId = Guid.NewGuid();
        await using AppDbContext db = fixture.CreateDbContext();
        UpdatePromoCodeHandler handler = new(db, StudioContext(tenantId));

        Func<Task> act = () => handler.Handle(
            new UpdatePromoCodeCommand(Guid.NewGuid(), new("X", 10m, null, false)), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ── DeletePromoCode ──────────────────────────────────────────────────────────

    [Fact]
    public async Task DeletePromoCode_ValidId_SetsDeletedAt()
    {
        Guid tenantId = Guid.NewGuid();
        Guid codeId = await SeedCode(tenantId, "DELETEME", 20m, null, false);

        await using AppDbContext db = fixture.CreateDbContext();
        DeletePromoCodeHandler handler = new(db, StudioContext(tenantId));
        await handler.Handle(new DeletePromoCodeCommand(codeId), default);

        await using AppDbContext verify = fixture.CreateDbContext();
        PromoCode? code = await verify.PromoCodes.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == codeId);
        code!.DeletedAt.Should().NotBeNull();
    }

    // ── GetPromoCodes ────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetPromoCodes_ReturnsTenantScopedCodesOnly()
    {
        Guid tenantA = Guid.NewGuid();
        Guid tenantB = Guid.NewGuid();
        await SeedCode(tenantA, "A CODE", 20m, null, false);
        await SeedCode(tenantB, "B CODE", 10m, null, true);

        await using AppDbContext db = fixture.CreateDbContext();
        GetPromoCodesHandler handler = new(db, StudioContext(tenantA));
        List<PromoCodeResponse> result = await handler.Handle(new GetPromoCodesQuery(), default);

        result.Should().ContainSingle(p => p.Code == "A CODE");
    }

    [Fact]
    public async Task GetPromoCodes_DeletedCodes_NotReturned()
    {
        Guid tenantId = Guid.NewGuid();
        Guid codeId = await SeedCode(tenantId, "TO DELETE", 20m, null, false);

        await using AppDbContext deleteCtx = fixture.CreateDbContext();
        PromoCode? code = await deleteCtx.PromoCodes.FindAsync(codeId);
        code!.DeletedAt = DateTime.UtcNow;
        await deleteCtx.SaveChangesAsync();

        await using AppDbContext db = fixture.CreateDbContext();
        GetPromoCodesHandler handler = new(db, StudioContext(tenantId));
        List<PromoCodeResponse> result = await handler.Handle(new GetPromoCodesQuery(), default);

        result.Should().NotContain(p => p.Id == codeId);
    }

    // ── Seed helpers ─────────────────────────────────────────────────────────────

    private async Task<Guid> SeedCode(
        Guid tenantId, string code, decimal? fixed_, decimal? percent, bool isActive)
    {
        await using AppDbContext ctx = fixture.CreateDbContext();
        PromoCode promoCode = new()
        {
            StudioId = tenantId,
            Code = code,
            AmountFixed = fixed_,
            AmountPercent = percent,
            IsActive = isActive
        };
        ctx.PromoCodes.Add(promoCode);
        await ctx.SaveChangesAsync();
        return promoCode.Id;
    }

    private async Task<PromoCodeResponse> RunCreateHandler(Guid tenantId, CreatePromoCodeRequest req)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        IDormantStudioContext tenant = NSubstitute.Substitute.For<IDormantStudioContext>();
        NSubstitute.SubstituteExtensions.Returns(tenant.GetStudioIdAsync(NSubstitute.Arg.Any<CancellationToken>()), tenantId);
        CreatePromoCodeHandler handler = new(db, tenant);
        return await handler.Handle(new CreatePromoCodeCommand(req), default);
    }

    private static IDormantStudioContext StudioContext(Guid studioId)
    {
        IDormantStudioContext context = NSubstitute.Substitute.For<IDormantStudioContext>();
        NSubstitute.SubstituteExtensions.Returns(context.GetStudioIdAsync(NSubstitute.Arg.Any<CancellationToken>()), studioId);
        return context;
    }
}
