using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Plays;

namespace SynthCrate.API.Extensions;

/// <summary>
/// Warns while no play-event retention period is set (risk-areas P4.3, decision F1, Legal): play events are then kept
/// indefinitely. Degraded, not unhealthy, and not tagged "ready", so it never takes a pod out of service.
/// </summary>
public class PlayRetentionHealthCheck(IOptions<RetentionOptions> options) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(options.Value.PlayEventDays is > 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("Retention:PlayEventDays is not configured; play events are kept indefinitely (decision F1)."));
}
