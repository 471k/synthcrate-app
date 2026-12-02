using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;

namespace SynthCrate.Application.Security.CspReports;

// Content-Security-Policy violation reports (PD32, D20 CSP5). The SPA sends the target policy as report-only; browsers
// post what it would have blocked here. Nothing is stored: each report is reduced to four fields and logged once, with
// no IP, user agent, full URL, query string, sample or line numbers (CLAUDE.md rule 3).

/// <summary>One violation, reduced to what the enforcement run needs.</summary>
public sealed record CspViolation(string Directive, string BlockedOrigin, string DocumentPath, string Disposition);

/// <summary>The two report formats browsers send.</summary>
public static class CspReportContentTypes
{
    /// <summary>The legacy <c>report-uri</c> format: one object under <c>csp-report</c>.</summary>
    public const string Legacy = "application/csp-report";

    /// <summary>The Reporting API (<c>report-to</c>, <c>Reporting-Endpoints</c>): an array of reports.</summary>
    public const string ReportingApi = "application/reports+json";

    public const int MaxBodyBytes = 16 * 1024;

    /// <summary>The media type without parameters (<c>; charset=...</c>), lowercased; null when absent.</summary>
    public static string? MediaType(string? contentType) =>
        string.IsNullOrWhiteSpace(contentType) ? null : contentType.Split(';')[0].Trim().ToLowerInvariant();
}

public record RecordCspReportCommand(string? ContentType, string Body) : IRequest<int>;

public class RecordCspReportValidator : AbstractValidator<RecordCspReportCommand>
{
    public RecordCspReportValidator()
    {
        RuleFor(x => CspReportContentTypes.MediaType(x.ContentType))
            .Must(t => t is CspReportContentTypes.Legacy or CspReportContentTypes.ReportingApi)
            .WithName("ContentType")
            .WithMessage("Unsupported report type.");
        RuleFor(x => x.Body).NotEmpty()
            .Must(b => Encoding.UTF8.GetByteCount(b) <= CspReportContentTypes.MaxBodyBytes)
            .WithMessage("The report is too large.");
    }
}

/// <summary>Parses either format, reduces each violation and logs it. Returns how many were logged.</summary>
public class RecordCspReportHandler(ILogger<RecordCspReportHandler> logger) : IRequestHandler<RecordCspReportCommand, int>
{
    /// <summary>At most this many reports are logged per request (a Reporting API batch can hold several).</summary>
    public const int MaxReportsPerRequest = 20;

    public Task<int> Handle(RecordCspReportCommand command, CancellationToken ct)
    {
        List<CspViolation> violations;
        try
        {
            violations = CspReportReducer.Parse(CspReportContentTypes.MediaType(command.ContentType)!, command.Body);
        }
        catch (JsonException)
        {
            logger.LogDebug("CSP report ignored: malformed JSON");
            throw; // ExceptionMiddleware answers 400
        }

        foreach (CspViolation v in violations.Take(MaxReportsPerRequest))
            logger.LogInformation("CSP violation {Directive} {BlockedOrigin} {DocumentPath} {Disposition}",
                v.Directive, v.BlockedOrigin, v.DocumentPath, v.Disposition);
        return Task.FromResult(Math.Min(violations.Count, MaxReportsPerRequest));
    }
}

/// <summary>The parsing and reduction rules (CSP5), pure so they can be unit-tested.</summary>
public static partial class CspReportReducer
{
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "inline", "eval", "wasm-eval", "trusted-types-policy", "trusted-types-sink", "self", "data", "blob",
    };

    public static List<CspViolation> Parse(string mediaType, string body)
    {
        using JsonDocument doc = JsonDocument.Parse(body);
        List<CspViolation> result = [];
        if (mediaType == CspReportContentTypes.Legacy)
        {
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("csp-report", out JsonElement report) && report.ValueKind == JsonValueKind.Object)
            {
                result.Add(Reduce(
                    Str(report, "effective-directive") ?? Str(report, "violated-directive"),
                    Str(report, "blocked-uri"),
                    Str(report, "document-uri"),
                    Str(report, "disposition")));
            }
            return result;
        }

        if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;
        foreach (JsonElement item in doc.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || Str(item, "type") != "csp-violation") continue;
            if (!item.TryGetProperty("body", out JsonElement b) || b.ValueKind != JsonValueKind.Object) continue;
            result.Add(Reduce(
                Str(b, "effectiveDirective"),
                Str(b, "blockedURL"),
                Str(b, "documentURL") ?? Str(item, "url"),
                Str(b, "disposition")));
        }
        return result;
    }

    public static CspViolation Reduce(string? directive, string? blocked, string? document, string? disposition) => new(
        Clean(FirstToken(directive), 40, "unknown"),
        BlockedOrigin(blocked),
        DocumentPath(document),
        disposition?.ToLowerInvariant() is "enforce" ? "enforce" : "report");

    /// <summary>Scheme and host (and port) of a blocked URL, or the keyword (inline, eval, data, blob, ...).</summary>
    public static string BlockedOrigin(string? blocked)
    {
        if (string.IsNullOrWhiteSpace(blocked)) return "none";
        string value = blocked.Trim();
        if (Keywords.Contains(value)) return value.ToLowerInvariant();
        if (Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
        {
            // On Linux a relative value ("/static/x.js") parses as an absolute file:// URI (PD37).
            if (uri.Scheme == Uri.UriSchemeFile && !value.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return "other";
            if (uri.Scheme is "data" or "blob" or "about" or "filesystem") return uri.Scheme;
            if (uri.Scheme is "http" or "https" or "ws" or "wss")
                return Clean(uri.IsDefaultPort ? $"{uri.Scheme}://{uri.Host}" : $"{uri.Scheme}://{uri.Host}:{uri.Port}", 200, "none");
            return Clean(uri.Scheme, 20, "none");
        }
        return "other";
    }

    /// <summary>The document's path only: no scheme, host, query string or fragment.</summary>
    public static string DocumentPath(string? document)
    {
        if (string.IsNullOrWhiteSpace(document)) return "/";
        string raw = document.Trim();
        // Only a web URL's parsed path is trusted: on Linux a relative value parses as file:// and AbsolutePath
        // would keep the query percent-escaped (PD37). Anything else falls back to the raw value.
        string path = Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https"
            ? uri.AbsolutePath
            : raw;
        int cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0) path = path[..cut];
        return Clean(path, 200, "/");
    }

    private static string? FirstToken(string? value) => value?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

    /// <summary>Printable characters only (no log injection), capped in length.</summary>
    private static string Clean(string? value, int max, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        string cleaned = Unprintable().Replace(value, "");
        return cleaned.Length == 0 ? fallback : cleaned.Length <= max ? cleaned : cleaned[..max];
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex(@"[^\x21-\x7E]")]
    private static partial Regex Unprintable();
}
