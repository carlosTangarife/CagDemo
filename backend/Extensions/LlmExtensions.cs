using System.ClientModel;
using Anthropic;
using CagDemo.Abstractions;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using CagDemo.Infrastructure.Resilience;
using Google.GenAI;
using Microsoft.Extensions.AI;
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

        services.AddKeyedSingleton<IEstimationService>("gemini", (_, _) =>
        {
            IChatClient client = new Client(apiKey: settings.ApiKey).AsIChatClient(settings.Model);
            ChatOptions options = new()
            {
                Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None },
                MaxOutputTokens = settings.MaxOutputTokens
            };
            return (IEstimationService)new AiEstimationService(client, options, "gemini", settings.Model);
        });
    }

    private static void AddAnthropicProvider(this IServiceCollection services, ProviderSettings settings)
    {
        if (!settings.Enabled || string.IsNullOrEmpty(settings.ApiKey)) { return; }

        services.AddKeyedSingleton<IEstimationService>("anthropic", (_, _) =>
        {
            IChatClient client = new AnthropicClient { ApiKey = settings.ApiKey }.AsIChatClient(settings.Model);
            ChatOptions options = new() { MaxOutputTokens = settings.MaxOutputTokens };
            return (IEstimationService)new AiEstimationService(client, options, "anthropic", settings.Model);
        });
    }

    private static void AddOpenAiProvider(this IServiceCollection services, ProviderSettings settings)
    {
        if (!settings.Enabled || string.IsNullOrEmpty(settings.ApiKey)) { return; }

        services.AddKeyedSingleton<IEstimationService>("openai", (_, _) =>
        {
            IChatClient client = new OpenAIClient(new ApiKeyCredential(settings.ApiKey))
                .GetChatClient(settings.Model)
                .AsIChatClient();
            ChatOptions options = new() { MaxOutputTokens = settings.MaxOutputTokens };
            return (IEstimationService)new AiEstimationService(client, options, "openai", settings.Model);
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

            services.AddKeyedSingleton<IEstimationService>(name, (_, _) =>
            {
                OpenAIClientOptions clientOptions = new() { Endpoint = endpoint };
                IChatClient client = new OpenAIClient(new ApiKeyCredential("lm-studio"), clientOptions)
                    .GetChatClient(model)
                    .AsIChatClient();
                ChatOptions options = new() { MaxOutputTokens = entry.MaxOutputTokens };
                return (IEstimationService)new AiEstimationService(client, options, provider: name, model: model);
            });
        }
    }
}
