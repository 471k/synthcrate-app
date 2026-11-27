using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;

namespace SynthCrate.UnitTests.Helpers;

internal static class FakeHubCallerContext
{
    /// <summary>A hub caller with the given user id (NameIdentifier) and role. The template took a tenant id; SynthCrate
    /// issues no tenant claim (P2).</summary>
    public static HubCallerContext Build(string connectionId, Guid? userId, string? role)
    {
        List<Claim> claims = [];
        if (userId is not null) claims.Add(new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString()));
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        ClaimsPrincipal user = new(new ClaimsIdentity(claims, "test"));

        HubCallerContext context = Substitute.For<HubCallerContext>();
        context.User.Returns(user);
        context.ConnectionId.Returns(connectionId);
        return context;
    }
}
