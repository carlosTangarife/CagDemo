using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using CagDemo.Infrastructure.Moderation;
using CagDemo.Infrastructure.Templates;

namespace CagDemo.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers cross-cutting infrastructure that is not owned by any single feature slice:
    /// metrics recording, the CAG reference-cache reader, the prompt template renderer, and the
    /// input moderation guardrail (Layer 2).
    /// </summary>
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IMetricsRecorder, MetricsRecorder>();
        services.AddSingleton<ICacheService, LocalFileCacheService>();
        services.AddSingleton<ITemplateRenderer, ScribanTemplateRenderer>();

        AddModeration(services, configuration);

        return services;
    }

    private static void AddModeration(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ModerationSettings>(configuration.GetSection(ModerationSettings.SectionName));

        ModerationSettings moderation = configuration.GetSection(ModerationSettings.SectionName).Get<ModerationSettings>() ?? new();
        ProviderSettings openAi = configuration.GetSection(LlmSettings.SectionName).GetSection(nameof(LlmSettings.OpenAI)).Get<ProviderSettings>() ?? new();

        // The OpenAI Moderation API is a standalone concern — wired only when an OpenAI key exists,
        // independent of which provider serves the estimate. Absent a key, the moderator runs the
        // local heuristics only.
        if (moderation.UseOpenAiModeration && openAi.Enabled && !string.IsNullOrWhiteSpace(openAi.ApiKey))
        {
            services.AddSingleton<IContentModerationClient>(
                new OpenAiContentModerationClient(openAi.ApiKey, moderation.OpenAiModel));
        }

        services.AddSingleton<IInputModerator, InputModerator>();
    }
}
