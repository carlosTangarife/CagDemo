using System.Security.Cryptography;
using System.Text;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Infrastructure;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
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
            new CachedEstimationDecorator(
                sp.GetRequiredService<ProviderFailoverPipeline>(),
                sp.GetRequiredService<IDistributedCache>(),
                redis.TtlSeconds,
                sp.GetRequiredService<ILogger<CachedEstimationDecorator>>(),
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

        string version = settings.PromptVersion;
        string templatesDir = Path.Combine(AppContext.BaseDirectory, "Templates", version);

        string systemContent = File.Exists(Path.Combine(templatesDir, "system.j2"))
            ? File.ReadAllText(Path.Combine(templatesDir, "system.j2"))
            : string.Empty;
        string userContent = File.Exists(Path.Combine(templatesDir, "user.j2"))
            ? File.ReadAllText(Path.Combine(templatesDir, "user.j2"))
            : string.Empty;
        string examplesContent = File.Exists(Path.Combine(templatesDir, "examples.j2"))
            ? File.ReadAllText(Path.Combine(templatesDir, "examples.j2"))
            : string.Empty;

        string raw = $"{provider}|{model}|{version}|{systemContent}|{userContent}|{examplesContent}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash)[..8];
    }
}
