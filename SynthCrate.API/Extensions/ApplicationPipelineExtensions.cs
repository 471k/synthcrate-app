using MediatR;
using SynthCrate.Application.Common.Behaviors;

namespace SynthCrate.API.Extensions;

public static class ApplicationPipelineExtensions
{
    /// <summary>
    /// The MediatR pipeline, outermost first: a request is validated, then the caller's email is checked where it must be
    /// confirmed (D68), then plan limits; what is left is audited around the handler.
    /// </summary>
    public static IServiceCollection AddApplicationPipeline(this IServiceCollection services)
    {
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ConfirmedEmailBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(PlanLimitBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
        return services;
    }
}
