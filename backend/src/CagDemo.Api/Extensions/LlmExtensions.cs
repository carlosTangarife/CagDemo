using System.ClientModel;
using Anthropic;
using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using CagDemo.Infrastructure.Resilience;
using CagDemo.Infrastructure.Templates;
using Google.GenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;
using OpenAI.Chat;

namespace CagDemo.Extensions;

public static class LlmExtensions
{
    public static IServiceCollection AddLlmServices(this IServiceCollection services, IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection(LlmSettings.SectionName);
        LlmSettings settings = section.Get<LlmSettings>() ?? new();

        services.Configure<LlmSettings>(section);
        services.AddSingleton<ICacheService, LocalFileCacheService>();
        services.AddSingleton<IPricingService, PricingService>();
        services.AddSingleton<ITemplateRenderer, ScribanTemplateRenderer>();

        services.AddGeminiProvider(settings.Gemini);
        services.AddAnthropicProvider(settings.Anthropic);
        services.AddOpenAiProvider(settings.OpenAI);
        services.AddLmStudioProviders(settings.LmStudio);

        services.AddSingleton<IErrorClassifier, HttpErrorClassifier>();
        services.AddSingleton<IBackoffStrategy>(_ => new ExponentialBackoffStrategy(settings.Resilience.InitialRetryDelayMs));
        services.AddSingleton<ResilientEstimationService>();

        return services;
    }

    private static void AddGeminiProvider(this IServiceCollection services, ProviderSettings settings)
    {
        if (!settings.Enabled || string.IsNullOrEmpty(settings.ApiKey)) { return; }

        services.AddKeyedSingleton<IEstimationService>("gemini", (sp, _) =>
        {
            IChatClient inner = new Client(apiKey: settings.ApiKey).AsIChatClient(settings.Model);
            IChatClient client = new ChatClientBuilder(inner)
                .UseLogging()
                .UseOpenTelemetry()
                .Build(sp);
            ChatOptions options = new()
            {
                Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None },
                MaxOutputTokens = settings.MaxOutputTokens
            };
            var renderer = sp.GetRequiredService<ITemplateRenderer>();
            string promptVersion = sp.GetRequiredService<IOptions<LlmSettings>>().Value.PromptVersion;
            return (IEstimationService)new AiEstimationService(client, renderer, promptVersion, options, "gemini", settings.Model);
        });
    }

    private static void AddAnthropicProvider(this IServiceCollection services, ProviderSettings settings)
    {
        if (!settings.Enabled || string.IsNullOrEmpty(settings.ApiKey)) { return; }

        services.AddKeyedSingleton<IEstimationService>("anthropic", (sp, _) =>
        {
            IChatClient inner = new AnthropicClient { ApiKey = settings.ApiKey }.AsIChatClient(settings.Model);
            IChatClient client = new ChatClientBuilder(inner)
                .UseLogging()
                .UseOpenTelemetry()
                .Build(sp);
            ChatOptions options = new() { MaxOutputTokens = settings.MaxOutputTokens };
            var renderer = sp.GetRequiredService<ITemplateRenderer>();
            string promptVersion = sp.GetRequiredService<IOptions<LlmSettings>>().Value.PromptVersion;
            return (IEstimationService)new AiEstimationService(client, renderer, promptVersion, options, "anthropic", settings.Model);
        });
    }

    private static void AddOpenAiProvider(this IServiceCollection services, ProviderSettings settings)
    {
        if (!settings.Enabled || string.IsNullOrEmpty(settings.ApiKey)) { return; }

        services.AddKeyedSingleton<IEstimationService>("openai", (sp, _) =>
        {
            IChatClient inner = new OpenAIClient(new ApiKeyCredential(settings.ApiKey))
                .GetChatClient(settings.Model)
                .AsIChatClient();
            IChatClient client = new ChatClientBuilder(inner)
                .UseLogging()
                .UseOpenTelemetry()
                .Build(sp);
            ChatOptions options = new() { MaxOutputTokens = settings.MaxOutputTokens };
            var renderer = sp.GetRequiredService<ITemplateRenderer>();
            string promptVersion = sp.GetRequiredService<IOptions<LlmSettings>>().Value.PromptVersion;
            return (IEstimationService)new AiEstimationService(client, renderer, promptVersion, options, "openai", settings.Model);
        });
    }

    private static void AddLmStudioProviders(this IServiceCollection services, LmStudioProviderSettings[] entries)
    {
        foreach (LmStudioProviderSettings entry in entries)
        {
            if (!entry.Enabled || string.IsNullOrWhiteSpace(entry.Name) || string.IsNullOrWhiteSpace(entry.Model))
            {
                continue;
            }

            string name = entry.Name;
            string model = entry.Model;
            Uri endpoint = new(entry.Endpoint);

            services.AddKeyedSingleton<IEstimationService>(name, (sp, _) =>
            {
                OpenAIClientOptions clientOptions = new() { Endpoint = endpoint };
                IChatClient inner = new OpenAIClient(new ApiKeyCredential("lm-studio"), clientOptions)
                    .GetChatClient(model)
                    .AsIChatClient();
                IChatClient client = new ChatClientBuilder(inner)
                    .UseLogging()
                    .UseOpenTelemetry()
                    .Build(sp);
                ChatOptions options = new() { MaxOutputTokens = entry.MaxOutputTokens };
                var renderer = sp.GetRequiredService<ITemplateRenderer>();
                string promptVersion = sp.GetRequiredService<IOptions<LlmSettings>>().Value.PromptVersion;
                return (IEstimationService)new AiEstimationService(client, renderer, promptVersion, options, provider: name, model: model);
            });
        }
    }
}
