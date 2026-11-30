using MediatR;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// Local dev sign-in (dev auto sign-in, Phi 2026-11-29): POST /api/v1/dev/sign-in signs in as a seeded demo account by
/// role, so the local app can be tested without signing up or typing a password. Mapped only when IsAllowed: the
/// Development environment AND DevAuth:Enabled=true (the run skill's start.sh sets both, with Seeding:Enabled). Any
/// other environment never maps it, whatever the configuration says. AllowAnonymous row in architecture.md.
/// </summary>
public static class DevAuthEndpoints
{
    public const string ConfigKey = "DevAuth:Enabled";

    public static bool IsAllowed(IHostEnvironment environment, IConfiguration configuration) =>
        environment.IsDevelopment() && configuration.GetValue<bool>(ConfigKey);

    public static void MapDevAuthEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/dev");
        group.MapPost("/sign-in", SignIn).AllowAnonymous().RequireRateLimiting("auth");
    }

    private static async Task<IResult> SignIn(DevSignInRequest request, ISender mediator, CancellationToken ct)
    {
        AuthResponse response = await mediator.Send(new DevSignInCommand(request), ct);
        return Results.Ok(response);
    }
}
