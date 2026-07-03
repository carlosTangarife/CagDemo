using System.Security.Cryptography;
using System.Text;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure;
using CagDemo.Infrastructure.Ai;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace CagDemo.Features.Estimation.Infrastructure;

/// <summary>
/// Semantic (L2) response cache. Sits between the exact-match (L1) decorator and the failover
/// pipeline, so it is only reached on an L1 miss. It embeds the request description and does a
/// bucketed nearest-neighbor lookup in the pgvector store. In shadow mode it logs the neighbor and
/// STILL calls the LLM and STILL writes — the bypass is disabled until <c>ShadowMode == false</c>.
/// Every failure (embedding or store) fails open to the inner service.
/// </summary>
public class SemanticCacheDecorator : IEstimationService
{
    private readonly IEstimationService _inner;
    private readonly IEmbeddingGenerator<string, Embedding<float>> _generator;
    private readonly ISemanticCacheStore _store;
    private readonly SemanticCacheSettings _settings;
    private readonly string _modelFingerprint;
    private readonly IMetricsRecorder _metrics;
    private readonly ILogger<SemanticCacheDecorator> _logger;

    public SemanticCacheDecorator(
        IEstimationService inner,
        IEmbeddingGenerator<string, Embedding<float>> generator,
        ISemanticCacheStore store,
        SemanticCacheSettings settings,
        string modelFingerprint,
        IMetricsRecorder metrics,
        ILogger<SemanticCacheDecorator> logger)
    {
        _inner = inner;
        _generator = generator;
        _store = store;
        _settings = settings;
        _modelFingerprint = modelFingerprint;
        _metrics = metrics;
        _logger = logger;
    }

    public async Task<EstimationOutcome> ExecuteAsync(
        EstimationRequest request,
        string cacheContext,
        CancellationToken cancellationToken = default)
    {
        if (!_settings.Enabled)
        {
            return await _inner.ExecuteAsync(request, cacheContext, cancellationToken);
        }

        // Fail-open: a broken embedding call must never take the request down (D10).
        ReadOnlyMemory<float>? embedding = await TryEmbedAsync(request.Description, cancellationToken);
        if (embedding is null)
        {
            return await _inner.ExecuteAsync(request, cacheContext, cancellationToken);
        }

        SemanticBucket bucket = BuildBucket(request, cacheContext);
        SemanticCacheHit? hit = await TryFindAsync(bucket, embedding.Value, cancellationToken);

        if (hit is not null)
        {
            bool aboveThreshold = hit.Score >= _settings.SimilarityThreshold;

            // "used" reflects the would-bypass decision (true even in shadow) — the calibration signal.
            _metrics.RecordSemanticLookup(hit.Score, aboveThreshold);

            if (aboveThreshold && !_settings.ShadowMode)
            {
                _logger.LogInformation("[SemanticCache] HIT score={Score} — serving cached neighbor", hit.Score);
                return new EstimationOutcome(hit.Result, new CallMetadata(
                    Provider: "cache", Model: "pgvector", InputTokens: 0, OutputTokens: 0,
                    FromCache: true, DurationMs: 0, FinishReason: null, CostEstimateUsd: 0,
                    CacheKind: CacheKind.Semantic, SimilarityScore: hit.Score));
            }

            _logger.LogInformation(
                "[SemanticCache] {Mode} neighbor score={Score} threshold={Threshold} wouldBypass={Would} — calling LLM",
                _settings.ShadowMode ? "shadow" : "below-threshold",
                hit.Score, _settings.SimilarityThreshold, aboveThreshold);
        }
        else
        {
            _metrics.RecordSemanticLookup(0, false);
        }

        EstimationOutcome outcome = await _inner.ExecuteAsync(request, cacheContext, cancellationToken);

        // Only cache real estimates — a rephrase must never inherit a cached decline (D7). The write
        // path stays active in shadow mode; otherwise there would be no neighbors to find.
        if (outcome.Result.Status == EstimationStatus.Estimated)
        {
            await TryWriteAsync(bucket, embedding.Value, outcome.Result, cancellationToken);
        }

        return outcome;
    }

    private async Task<ReadOnlyMemory<float>?> TryEmbedAsync(string text, CancellationToken ct)
    {
        try
        {
            GeneratedEmbeddings<Embedding<float>> result = await _generator.GenerateAsync([text], cancellationToken: ct);
            return result[0].Vector;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[SemanticCache] embedding unavailable — bypassing L2");
            return null;
        }
    }

    private async Task<SemanticCacheHit?> TryFindAsync(SemanticBucket bucket, ReadOnlyMemory<float> embedding, CancellationToken ct)
    {
        try
        {
            return await _store.FindNearestAsync(bucket, embedding, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[SemanticCache] lookup failed — bypassing L2");
            return null;
        }
    }

    private async Task TryWriteAsync(SemanticBucket bucket, ReadOnlyMemory<float> embedding, EstimationResult result, CancellationToken ct)
    {
        try
        {
            await _store.WriteAsync(bucket, embedding, result, _settings.TtlSeconds, ct);
            _logger.LogInformation("[SemanticCache] wrote entry (TTL {Ttl}s)", _settings.TtlSeconds);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[SemanticCache] write failed — result not cached in L2");
        }
    }

    private SemanticBucket BuildBucket(EstimationRequest request, string cacheContext) =>
        new(request.ProjectType, request.DetailLevel, request.OutputFormat, ComputeSha256Hex(cacheContext), _modelFingerprint);

    private static string ComputeSha256Hex(string input)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash);
    }
}
