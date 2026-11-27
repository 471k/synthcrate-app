
namespace SynthCrate.API.Extensions;

public static class AuthorizationExtensions
{
    public static IServiceCollection AddApiAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy("ListenerOnly", p => p.RequireRole("listener"))
            .AddPolicy("ListenerAndAbove", p => p.RequireRole("listener", "creator", "label_manager", "admin"))
            .AddPolicy("CreatorAndAbove", p => p.RequireRole("creator", "label_manager", "admin"))
            .AddPolicy("LabelManagerOnly", p => p.RequireRole("label_manager", "admin"))
            // ExternalApiAccess (studio API keys) went with the studio features (Phi, 2026-11-25).
            .AddPolicy("AdminOnly", p => p.RequireRole("admin"));

        return services;
    }
}
