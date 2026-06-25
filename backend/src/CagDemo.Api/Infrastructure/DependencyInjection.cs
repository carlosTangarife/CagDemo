using CagDemo.Infrastructure.Cache;
using CagDemo.Infrastructure.Templates;

namespace CagDemo.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers cross-cutting infrastructure that is not owned by any single feature slice:
    /// metrics recording, the CAG reference-cache reader, and the prompt template renderer.
    /// </summary>
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IMetricsRecorder, MetricsRecorder>();
        services.AddSingleton<ICacheService, LocalFileCacheService>();
        services.AddSingleton<ITemplateRenderer, ScribanTemplateRenderer>();

        return services;
    }
}
