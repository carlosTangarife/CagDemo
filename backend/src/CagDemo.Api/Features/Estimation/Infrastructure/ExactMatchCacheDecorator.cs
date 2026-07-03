using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace CagDemo.Features.Estimation.Infrastructure;

public class ExactMatchCacheDecorator : IEstimationService
{
    private readonly IEstimationService _inner;
    private readonly IDistributedCache _cache;
    private readonly int _ttlSeconds;
    private readonly ILogger<ExactMatchCacheDecorator> _logger;
    private readonly IMetricsRecorder _metrics;
    private readonly string _modelFingerprint;

    public ExactMatchCacheDecorator(
        IEstimationService inner,
        IDistributedCache cache,
        int ttlSeconds,
        ILogger<ExactMatchCacheDecorator> logger,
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

    public async Task<EstimationOutcome> ExecuteAsync(
        EstimationRequest request,
        string cacheContext,
        CancellationToken cancellationToken = default)
    {
        string key = BuildKey(request, cacheContext, _modelFingerprint);

        EstimationResult? cached = await TryGetAsync(key, cancellationToken);
        if (cached is not null)
        {
            _metrics.RecordCacheHit();
            _logger.LogInformation("[Cache] HIT {Key}", key);
            return new EstimationOutcome(cached, new CallMetadata(
                Provider: "cache", Model: "redis", InputTokens: 0, OutputTokens: 0,
                FromCache: true, DurationMs: 0, FinishReason: null, CostEstimateUsd: 0,
                CacheKind: CacheKind.Exact));
        }

        _metrics.RecordCacheMiss();
        _logger.LogInformation("[Cache] MISS {Key}", key);

        EstimationOutcome outcome = await _inner.ExecuteAsync(request, cacheContext, cancellationToken);
        await TrySetAsync(key, JsonSerializer.Serialize(outcome.Result));
        return outcome;
    }

    private async Task<EstimationResult?> TryGetAsync(string key, CancellationToken ct)
    {
        try
        {
            string? json = await _cache.GetStringAsync(key, ct);
            return json is null ? null : JsonSerializer.Deserialize<EstimationResult>(json);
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
        string requestHash = ComputeSha256Hex(SerializeRequest(request));
        string contextHash = ComputeSha256Hex(context);
        return $"estimation:{requestHash}:{contextHash}:{modelFingerprint}";
    }

    private static readonly JsonSerializerOptions _keyJsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    // Canonical serialization of the request used to derive the cache key. Lives here because the
    // cache key is an infrastructure concern — the domain record stays a pure data shape.
    internal static string SerializeRequest(EstimationRequest request) =>
        JsonSerializer.Serialize(request, _keyJsonOptions);

    private static string ComputeSha256Hex(string input)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash);
    }
}
