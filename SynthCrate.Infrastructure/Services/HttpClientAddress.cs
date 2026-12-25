using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// The hashed client address (D68), for limits that count per address. <c>X-Forwarded-For</c> is not read here:
/// ForwardedHeadersMiddleware has already put the real client address on the connection.
/// </summary>
public class HttpClientAddress(IHttpContextAccessor accessor) : IClientAddress
{
    public string Hash => HashOf(accessor.HttpContext?.Connection.RemoteIpAddress);

    public static string HashOf(IPAddress? address) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address?.ToString() ?? "unknown")));
}
