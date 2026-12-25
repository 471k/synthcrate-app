using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using SynthCrate.Domain.Exceptions;
using Stripe;

namespace SynthCrate.API.Middleware;

public class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    /// <summary>nginx's de-facto "Client Closed Request" — not a real HTTP status, but the widely used
    /// convention for a request the client abandoned before the server answered.</summary>
    private const int ClientClosedRequest = 499;

    private async Task HandleExceptionAsync(HttpContext context, Exception ex)
    {
        // A client that gives up on a request (closed tab, dropped connection, a Kubernetes probe hitting
        // its own timeout) surfaces here as an OperationCanceledException tied to the request's OWN
        // cancellation token. That is not a server fault: don't log it as an error (it made every prod
        // deploy log one "Unhandled exception" from a cancelled health probe) and don't try to write an
        // error body to a connection nobody is reading. Deliberately gated on RequestAborted, so a
        // cancellation that did NOT come from the client (a server-side timeout, a bug) still falls
        // through to the 500 + error log below.
        if (ex is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
        {
            logger.LogDebug("Request cancelled by the client");
            if (!context.Response.HasStarted)
                context.Response.StatusCode = ClientClosedRequest;
            return;
        }

        (int statusCode, string message, string? code) = ex switch
        {
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "Invalid or missing request body.", (string?)null),
            JsonException => (StatusCodes.Status400BadRequest, "Invalid JSON in request body.", null),
            ValidationException ve => (StatusCodes.Status422UnprocessableEntity,
                                                string.Join("; ", ve.Errors.Select(e => e.ErrorMessage)), null),
            PreviewsOffException => (StatusCodes.Status404NotFound, ex.Message, "PREVIEWS_OFF"), // D60 (PD149)
            NotFoundException => (StatusCodes.Status404NotFound, ex.Message, null),
            ConflictException => (StatusCodes.Status409Conflict, ex.Message, null),
            GoneException => (StatusCodes.Status410Gone, ex.Message, null),
            MovedPermanentlyException => (StatusCodes.Status301MovedPermanently, ex.Message, null),
            // Unique-index race (e.g. two reviews of one image by the same user) — 1062 = duplicate key
            DbUpdateException { InnerException: MySqlException { Number: 1062 } }
                                            => (StatusCodes.Status409Conflict,
                                                "This action was already completed by another request. Refresh and try again.", null),
            CancellationQuoteChangedException => (StatusCodes.Status409Conflict, ex.Message, "CANCELLATION_QUOTE_CHANGED"),
            ForbiddenException => (StatusCodes.Status403Forbidden, ex.Message, null),
            // D68 (SE11): the page offers to send the confirmation link again.
            EmailNotConfirmedException => (StatusCodes.Status403Forbidden, ex.Message, "EMAIL_NOT_CONFIRMED"),
            SubscriptionRequiredException => (StatusCodes.Status402PaymentRequired, ex.Message, null),
            // Upload quotas (risk-areas P3.3): time-based ones are 429 with Retry-After, the rest 403.
            QuotaExceededException { RetryAfter: not null } => (StatusCodes.Status429TooManyRequests, ex.Message, "QUOTA_EXCEEDED"),
            QuotaExceededException => (StatusCodes.Status403Forbidden, ex.Message, "QUOTA_EXCEEDED"),
            PlanLimitExceededException => (StatusCodes.Status403Forbidden, ex.Message, "PLAN_LIMIT_EXCEEDED"),
            // D51 (AS4, AS10): too many confirmation links asked for, or too many failed confirmations. 429 with Retry-After.
            TooManyAttemptsException => (StatusCodes.Status429TooManyRequests, ex.Message, "TOO_MANY_ATTEMPTS"),
            PasswordResetTokenInvalidException => (StatusCodes.Status422UnprocessableEntity, ex.Message, "RESET_TOKEN_INVALID"),
            ChangeEmailTokenInvalidException => (StatusCodes.Status422UnprocessableEntity, ex.Message, "CHANGE_EMAIL_TOKEN_INVALID"),
            // D68 (SE13): the pages offer to create an account, or sign in instead.
            NoOAuthAccountException => (StatusCodes.Status422UnprocessableEntity, ex.Message, "NO_ACCOUNT"),
            AlreadyRegisteredException => (StatusCodes.Status422UnprocessableEntity, ex.Message, "ALREADY_REGISTERED"),
            BusinessRuleViolationException => (StatusCodes.Status422UnprocessableEntity, ex.Message, null),
            PaymentProviderNotConnectedException => (StatusCodes.Status422UnprocessableEntity, ex.Message, "PAYMENT_PROVIDER_NOT_CONNECTED"),
            ServiceUnavailableException => (StatusCodes.Status503ServiceUnavailable, ex.Message, null),
            UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, ex.Message, null),
            StripeException stripeEx => (StatusCodes.Status502BadGateway,
                                                stripeEx.StripeError?.Message ?? stripeEx.Message, null),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.", null)
        };

        if (statusCode == StatusCodes.Status500InternalServerError)
            logger.LogError(ex, "Unhandled exception");

        // Risk-areas P6.1: an old public slug answers 301 with the resource's current path.
        if (ex is MovedPermanentlyException moved) context.Response.Headers.Location = moved.Location;

        if (ex is QuotaExceededException { RetryAfter: TimeSpan retryAfter })
            context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (ex is TooManyAttemptsException tooMany)
            context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(tooMany.RetryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";

        object body = code is not null
            ? new { status = statusCode, message, code }
            : new { status = statusCode, message };

        await context.Response.WriteAsync(JsonSerializer.Serialize(body));
    }
}
