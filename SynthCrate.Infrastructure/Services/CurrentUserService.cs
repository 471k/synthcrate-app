using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services;

public class CurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid UserId =>
        Guid.TryParse(
            httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier),
            out Guid id) ? id : Guid.Empty;

    public string Role =>
        httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;

    public string? Email =>
        httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Email);

    public bool IsAuthenticated =>
        httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated ?? false;

    public Guid? SessionId => SessionIdOf(httpContextAccessor.HttpContext?.User);

    /// <summary>
    /// The <c>sid</c> claim. The JWT handler renames it to <see cref="ClaimTypes.Sid"/> on the way in, as it does
    /// <c>sub</c>; a handler with that mapping off leaves the short name.
    /// </summary>
    public static Guid? SessionIdOf(ClaimsPrincipal? user) =>
        Guid.TryParse(user?.FindFirstValue(ClaimTypes.Sid) ?? user?.FindFirstValue(JwtRegisteredClaimNames.Sid), out Guid id)
            ? id
            : null;
}
