using System.Security.Cryptography;
using System.Text;
using CagDemo.Abstractions;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Guardrails;
using CagDemo.Infrastructure.Resilience;
using Microsoft.Extensions.Caching.Distributed;

namespace CagDemo.Extensions;

public static class GuardrailExtensions
{
    public static IServiceCollection AddGuardrails(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IMetricsRecorder, MetricsRecorder>();
        RedisSettings redis = configuration.GetSection(RedisSettings.SectionName).Get<RedisSettings>() ?? new();
        string fingerprint = ComputeModelFingerprint(configuration);

        services.AddStackExchangeRedisCache(options =>
        {
            options.Configuration = redis.ConnectionString;
        });

        services.AddSingleton<IEstimationService>(sp =>
            new CachedEstimationService(
                sp.GetRequiredService<ResilientEstimationService>(),
                sp.GetRequiredService<IDistributedCache>(),
                redis.TtlSeconds,
                sp.GetRequiredService<ILogger<CachedEstimationService>>(),
                sp.GetRequiredService<IMetricsRecorder>(),
                fingerprint));

        return services;
    }

    private static string ComputeModelFingerprint(IConfiguration configuration)
    {
        LlmSettings settings = configuration.GetSection(LlmSettings.SectionName).Get<LlmSettings>() ?? new();
        string provider = settings.Resilience.PrimaryProvider.ToLowerInvariant();

        string model = provider switch
        {
            "gemini" => settings.Gemini.Model,
            "anthropic" => settings.Anthropic.Model,
            "openai" => settings.OpenAI.Model,
            _ => "unknown"
        };

        string promptPath = Path.Combine(AppContext.BaseDirectory, "Templates", "system_prompt.md");
        string promptContent = File.Exists(promptPath) ? File.ReadAllText(promptPath) : string.Empty;

        string raw = $"{provider}|{model}|{promptContent}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash)[..8];
    }
}
