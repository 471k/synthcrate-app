using Microsoft.AspNetCore.Http;
using SynthCrate.Application.Auth.Sessions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services;

/// <summary>D68 (SE6): the device's label from the request's user agent, which itself is never stored or logged.</summary>
public class HttpClientDevice(IHttpContextAccessor accessor, IUserAgentParser parser) : IClientDevice
{
    public string? Label
    {
        get
        {
            HttpContext? http = accessor.HttpContext;
            if (http is null) return null;
            (_, string? browser, string? os) = parser.Parse(http.Request.Headers.UserAgent.ToString());
            return DeviceLabel.From(browser, os);
        }
    }
}
