using System.Security.Claims;
using Serilog;

namespace SynthCrate.API.Middleware;

/// <summary>
/// Tags the per-request HTTP summary log line with request_id (always) and
/// user_id (once authentication has run). The template also set tenant_id; SynthCrate
/// has no tenant (P2.6). Never enrich with PII
/// (names, emails, phone numbers, card data) — see CLAUDE.md logging rule.
/// </summary>
public static class RequestLoggingEnrichment
{
    public static void Enrich(IDiagnosticContext diagnosticContext, HttpContext httpContext)
    {
        diagnosticContext.Set("request_id", httpContext.TraceIdentifier);

        if (httpContext.User.Identity?.IsAuthenticated != true) return;

        string? userId = httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (userId is not null) diagnosticContext.Set("user_id", userId);
    }
}
