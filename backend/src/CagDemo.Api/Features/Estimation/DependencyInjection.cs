using System.ClientModel;
using Anthropic;
using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Infrastructure;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using CagDemo.Infrastructure.Resilience;
using CagDemo.Infrastructure.Templates;
using FluentValidation;
using Google.GenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using OpenAI;
using OpenAI.Chat;

namespace CagDemo.Features.Estimation;

public static class DependencyInjection
{
    /// <summary>
    /// Owns the full Estimation slice wiring: LLM providers (keyed), resilience primitives,
    /// the provider-failover pipeline, and the Redis-backed cache decorator that is exposed
    /// as the single <see cref="IEstimationService"/>. Cross-cutting infra (renderer, cache
    /// reader, metrics) is registered separately via <c>AddSharedInfrastructure</c>.
    /// </summary>
    public static IServiceCollection AddEstimationFeature(this IServiceCollection services, IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection(LlmSettings.SectionName);
        LlmSettings settings = section.Get<LlmSettings>() ?? new();
        services.Configure<LlmSettings>(section);

        services.AddSingleton<IPricingService, PricingService>();

        // Use-case orchestrator. Scoped because it consumes the scoped IValidator<EstimationResult>.
        services.AddScoped<EstimationHandler>();

        // LLM providers — each registered as a keyed IEstimationService.
        services.AddGeminiProvider(settings.Gemini);
        services.AddAnthropicProvider(settings.Anthropic);
        services.AddOpenAiProvider(settings.OpenAI);
        services.AddLmStudioProviders(settings.LmStudio);

        // Resilience primitives consumed by the failover pipeline.
        services.AddSingleton<IErrorClassifier, HttpErrorClassifier>();
        services.AddSingleton<IBackoffStrategy>(_ => new ExponentialBackoffStrategy(settings.Resilience.InitialRetryDelayMs));

        // Concrete type only — avoids circular resolution when the cache decorator wraps it.
        services.AddSingleton<ProviderFailoverPipeline>();

        // Redis cache + the outer decorator, exposed as the sole IEstimationService.
        RedisSettings redis = configuration.GetSection(RedisSettings.SectionName).Get<RedisSettings>() ?? new();
        services.AddStackExchangeRedisCache(options =>
        {
            options.Configuration = redis.ConnectionString;
        });

        services.AddSingleton<IEstimationService>(sp =>
        {
            // Computed lazily so templates are read from ContentRootPath (the same copy the
            // renderer renders), not AppContext.BaseDirectory.
            LlmSettings llm = sp.GetRequiredService<IOptions<LlmSettings>>().Value;
            string contentRoot = sp.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
            string fingerprint = ModelFingerprint.Compute(llm, contentRoot);

            return new CachedEstimationDecorator(
                sp.GetRequiredService<ProviderFailoverPipeline>(),
                sp.GetRequiredService<IDistributedCache>(),
                redis.TtlSeconds,
                sp.GetRequiredService<ILogger<CachedEstimationDecorator>>(),
                sp.GetRequiredService<IMetricsRecorder>(),
                fingerprint);
        });

        return services;
    }

    private static void AddGeminiProvider(this IServiceCollection services, ProviderSettings settings)
    {
        if (!settings.Enabled || string.IsNullOrEmpty(settings.ApiKey)) { return; }

        services.AddKeyedSingleton<IEstimationService>("gemini", (sp, _) =>
        {
            IChatClient inner = new Client(apiKey: settings.ApiKey).AsIChatClient(settings.Model);
            ChatOptions options = new()
            {
                Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None },
                MaxOutputTokens = settings.MaxOutputTokens
            };
            return BuildService(sp, inner, options, "gemini", settings.Model);
        });
    }

    private static void AddAnthropicProvider(this IServiceCollection services, ProviderSettings settings)
    {
        if (!settings.Enabled || string.IsNullOrEmpty(settings.ApiKey)) { return; }

        services.AddKeyedSingleton<IEstimationService>("anthropic", (sp, _) =>
        {
            IChatClient inner = new AnthropicClient { ApiKey = settings.ApiKey }.AsIChatClient(settings.Model);
            ChatOptions options = new() { MaxOutputTokens = settings.MaxOutputTokens };
            return BuildService(sp, inner, options, "anthropic", settings.Model);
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
            ChatOptions options = new() { MaxOutputTokens = settings.MaxOutputTokens };
            return BuildService(sp, inner, options, "openai", settings.Model);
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
                ChatOptions options = new() { MaxOutputTokens = entry.MaxOutputTokens };
                return BuildService(sp, inner, options, name, model);
            });
        }
    }

    // Shared wiring for every provider: wrap the raw IChatClient with logging + OTEL,
    // resolve the renderer and prompt version, and construct the AiEstimationService.
    // Only the inner IChatClient + ChatOptions are provider-specific.
    private static IEstimationService BuildService(
        IServiceProvider sp,
        IChatClient inner,
        ChatOptions options,
        string name,
        string model)
    {
        IChatClient client = new ChatClientBuilder(inner)
            .UseLogging()
            .UseOpenTelemetry()
            .Build(sp);

        ITemplateRenderer renderer = sp.GetRequiredService<ITemplateRenderer>();
        LlmSettings llm = sp.GetRequiredService<IOptions<LlmSettings>>().Value;
        IMetricsRecorder metrics = sp.GetRequiredService<IMetricsRecorder>();

        // The service is a (keyed) singleton, so it must not capture the scoped DI validator.
        // EstimationResultValidator is stateless — a fresh instance is the correct, captive-free choice.
        IValidator<EstimationResult> validator = new EstimationResultValidator();

        return new AiEstimationService(
            client, renderer, llm.PromptVersion, validator, metrics,
            llm.Resilience.MaxContentRetries, options, name, model);
    }
}
