using FluentValidation;
using MediatR;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Traffic.Commands;

public record RecordTrafficEventCommand(
    Guid VisitorId,
    Guid? UserId,
    string? Role,
    string Path,
    GeoIpResult? Geo,
    string? IpHash,
    string? DeviceType,
    string? Browser,
    string? Os) : IRequest;

/// <summary>
/// Thin persist handler, mirroring LogHelpSearchHandler's shape. The template also attributed each event to a
/// studio (from the tenant claim, or from a studio or artist slug in Path); studios went with tenancy (P2).
/// </summary>
public class RecordTrafficEventHandler(IAppDbContext db) : IRequestHandler<RecordTrafficEventCommand>
{
    public async Task Handle(RecordTrafficEventCommand command, CancellationToken ct)
    {
        TrafficEvent trafficEvent = TrafficEvent.Create(
            visitorId: command.VisitorId,
            userId: command.UserId,
            role: command.Role,
            path: command.Path,
            countryCode: command.Geo?.CountryCode,
            country: command.Geo?.Country,
            regionCode: command.Geo?.RegionCode,
            region: command.Geo?.Region,
            city: command.Geo?.City,
            postalCode: command.Geo?.PostalCode,
            continentCode: command.Geo?.ContinentCode,
            continent: command.Geo?.Continent,
            latitude: command.Geo?.Latitude,
            longitude: command.Geo?.Longitude,
            accuracyRadiusKm: command.Geo?.AccuracyRadiusKm,
            timeZone: command.Geo?.TimeZone,
            asnNumber: command.Geo?.AsnNumber,
            asnOrganization: command.Geo?.AsnOrganization,
            ipHash: command.IpHash,
            deviceType: command.DeviceType,
            browser: command.Browser,
            os: command.Os);

        db.TrafficEvents.Add(trafficEvent);
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>The lengths of the columns. Not the path's: <see cref="TrafficEvent.Create"/> cuts a long one.</summary>
public class RecordTrafficEventValidator : AbstractValidator<RecordTrafficEventCommand>
{
    public RecordTrafficEventValidator()
    {
        RuleFor(x => x.VisitorId).NotEmpty();
        RuleFor(x => x.Path).NotEmpty();
        RuleFor(x => x.Role).MaximumLength(20);
        RuleFor(x => x.IpHash).MaximumLength(64);
        RuleFor(x => x.DeviceType).MaximumLength(20);
        RuleFor(x => x.Browser).MaximumLength(50);
        RuleFor(x => x.Os).MaximumLength(50);
    }
}
