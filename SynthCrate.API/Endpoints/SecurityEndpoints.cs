using System.Text;
using MediatR;
using SynthCrate.Application.Security.CspReports;

namespace SynthCrate.API.Endpoints;

/// <summary>
/// Browser security reports (D20). <c>POST /api/v1/csp-reports</c> takes Content-Security-Policy violation reports in
/// both formats. Anonymous by necessity (browsers send them without credentials): AllowAnonymous Exceptions row in
/// architecture.md, with a per-client rate limit, a 16 KB body cap, nothing stored and reduced fields only.
/// </summary>
public static class SecurityEndpoints
{
    public static void MapSecurityEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/csp-reports", RecordCspReport)
           .AllowAnonymous()
           .RequireRateLimiting("csp-report")
           .DisableAntiforgery();
    }

    /// <summary>Reads at most the cap plus one byte (413 past it), then hands the text to the command.</summary>
    private static async Task<IResult> RecordCspReport(HttpRequest request, ISender mediator, CancellationToken ct)
    {
        if (request.ContentLength > CspReportContentTypes.MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        byte[] buffer = new byte[CspReportContentTypes.MaxBodyBytes + 1];
        int read = 0;
        while (read < buffer.Length)
        {
            int n = await request.Body.ReadAsync(buffer.AsMemory(read), ct);
            if (n == 0) break;
            read += n;
        }
        if (read > CspReportContentTypes.MaxBodyBytes) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

        await mediator.Send(new RecordCspReportCommand(request.ContentType, Encoding.UTF8.GetString(buffer, 0, read)), ct);
        return Results.NoContent();
    }
}
