using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using CagDemo.Abstractions;
using CagDemo.Features.Estimation;
using CagDemo.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace CagDemo.Infrastructure.Guardrails;

public class CachedEstimationService : IEstimationService
{
    private readonly IEstimationService _inner;
    private readonly IDistributedCache _cache;
    private readonly int _ttlSeconds;
    private readonly ILogger<CachedEstimationService> _logger;
    private readonly IMetricsRecorder _metrics;
    private readonly string _modelFingerprint;

    public CachedEstimationService(
        IEstimationService inner,
        IDistributedCache cache,
        int ttlSeconds,
        ILogger<CachedEstimationService> logger,
        IMetricsRecorder metrics,
        string modelFingerprint)
    {
        _inner = inner;
        _cache = cache;
        _ttlSeconds = ttlSeconds;
        _logger = logger;
        _metrics = metrics;
        _modelFingerprint = modelFingerprint;
        _logger.LogInformation("[Cache] Model fingerprint: {Fingerprint}", _modelFingerprint);
    }

    public async IAsyncEnumerable<EstimationUpdate> EstimateProjectStreamAsync(
        EstimationRequest request,
        string cacheContext,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        string key = BuildKey(request, cacheContext, _modelFingerprint);

        string? cached = await TryGetAsync(key, cancellationToken);
        if (cached is not null)
        {
            _metrics.RecordCacheHit();
            _logger.LogInformation("[Cache] HIT {Key}", key);
            yield return new EstimationUpdate(Text: cached);
            yield return new EstimationUpdate(Metadata: new CallMetadata(
                Provider: "cache", Model: "redis", InputTokens: 0, OutputTokens: 0,
                FromCache: true, DurationMs: 0, FinishReason: null, CostEstimateUsd: 0));
            yield break;
        }

        _metrics.RecordCacheMiss();
        _logger.LogInformation("[Cache] MISS {Key}", key);
        var buffer = new StringBuilder();

        await foreach (EstimationUpdate update in _inner.EstimateProjectStreamAsync(request, cacheContext, cancellationToken))
        {
            if (update.Text is not null)
            {
                buffer.Append(update.Text);
                yield return update;
            }
            else if (update.Metadata is not null)
            {
                await TrySetAsync(key, buffer.ToString());
                yield return update;
            }
        }
    }

    private async Task<string?> TryGetAsync(string key, CancellationToken ct)
    {
        try
        {
            return await _cache.GetStringAsync(key, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Cache] Redis unavailable on GET — bypassing cache");
            return null;
        }
    }

    private async Task TrySetAsync(string key, string value)
    {
        try
        {
            await _cache.SetStringAsync(key, value,
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(_ttlSeconds)
                },
                CancellationToken.None);
            _logger.LogInformation("[Cache] SET {Key} (TTL {Ttl}s)", key, _ttlSeconds);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Cache] Redis unavailable on SET — response not cached");
        }
    }

    private static string BuildKey(EstimationRequest request, string context, string modelFingerprint)
    {
        string requestString = $"{request.Description}|{request.ProjectType}|{request.DetailLevel}|{request.OutputFormat}";
        string requestHash = Hash64(requestString.ToLowerInvariant());
        string contextHash = Hash64(context);
        return $"estimation:{requestHash}:{contextHash}:{modelFingerprint}";
    }

    private static string Hash64(string input)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash);
    }
}
