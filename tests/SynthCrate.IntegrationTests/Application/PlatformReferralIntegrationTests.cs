using FluentAssertions;
using SynthCrate.Application.Platform.Commands;
using SynthCrate.Application.Platform.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

[Collection("Database")]
public class PlatformReferralIntegrationTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task GetPlatformReferralCodes_ReturnsCrossStudioCodes()
    {
        Guid studioId = await SeedStudioWithCode("TESTREF1");

        await using AppDbContext db = fixture.CreateDbContext();
        GetPlatformReferralCodesHandler handler = new(db, new TestAppSettings());

        List<PlatformReferralCodeResponse> result =
            await handler.Handle(new GetPlatformReferralCodesQuery(), default);

        PlatformReferralCodeResponse? code = result.FirstOrDefault(r => r.StudioId == studioId);
        code.Should().NotBeNull();
        code!.Code.Should().Be("TESTREF1");
        code.ShareUrl.Should().Be("https://synthcrate.test/register?ref=TESTREF1");
        code.IsActive.Should().BeTrue();
        code.RedemptionCount.Should().Be(0);
    }

    [Fact]
    public async Task DeactivateReferralCode_ExistingCode_SetsIsActiveFalse()
    {
        Guid codeId = await SeedCode("DEACREF1");

        await using AppDbContext db = fixture.CreateDbContext();
        DeactivateReferralCodeHandler handler = new(db);

        await handler.Handle(new DeactivateReferralCodeCommand(codeId), default);

        await using AppDbContext verifyDb = fixture.CreateDbContext();
        ReferralCode? stored = await verifyDb.ReferralCodes.FindAsync(codeId);
        stored.Should().NotBeNull();
        stored!.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task DeactivateReferralCode_NonExistentId_ThrowsNotFoundException()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        DeactivateReferralCodeHandler handler = new(db);

        Func<Task> act = () => handler.Handle(
            new DeactivateReferralCodeCommand(Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private async Task<Guid> SeedStudioWithCode(string code)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Studio studio = new()
        {
            Name = $"Ref Studio {Guid.NewGuid():N}"[..25],
            Slug = Guid.NewGuid().ToString("N")[..20],
            City = "Lisbon",
            OwnerEmail = $"{Guid.NewGuid():N}@test.com",
            IsActive = true,
            TrialExpiresAt = DateTime.UtcNow.AddDays(14),
        };
        db.Studios.Add(studio);
        await db.SaveChangesAsync();

        db.ReferralCodes.Add(new ReferralCode
        {
            StudioId = studio.Id,
            Code = code,
            IsActive = true,
        });
        await db.SaveChangesAsync();
        return studio.Id;
    }

    private async Task<Guid> SeedCode(string code)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Studio studio = new()
        {
            Name = $"Ref Studio {Guid.NewGuid():N}"[..25],
            Slug = Guid.NewGuid().ToString("N")[..20],
            City = "Lisbon",
            OwnerEmail = $"{Guid.NewGuid():N}@test.com",
            IsActive = true,
            TrialExpiresAt = DateTime.UtcNow.AddDays(14),
        };
        db.Studios.Add(studio);
        await db.SaveChangesAsync();

        ReferralCode referralCode = new()
        {
            StudioId = studio.Id,
            Code = code,
            IsActive = true,
        };
        db.ReferralCodes.Add(referralCode);
        await db.SaveChangesAsync();
        return referralCode.Id;
    }
}
