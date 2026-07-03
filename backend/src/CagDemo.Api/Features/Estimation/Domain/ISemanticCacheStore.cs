namespace CagDemo.Features.Estimation.Domain;

/// <summary>
/// Deterministic bucket that scopes a semantic lookup. It is exactly the exact-match cache key
/// MINUS the free-text description: identical enums + context + model fingerprint. Nearest-neighbor
/// search runs only within a single bucket, so a "Detailed narrative" never matches a "Summary table",
/// and a changed <see cref="ModelFingerprint"/> orphans old rows automatically (no manual invalidation).
/// </summary>
public record SemanticBucket(
    ProjectType ProjectType,
    DetailLevel DetailLevel,
    OutputFormat OutputFormat,
    string ContextHash,
    string ModelFingerprint);

/// <summary>The nearest stored neighbor and its cosine similarity (0–1, higher = closer).</summary>
public record SemanticCacheHit(EstimationResult Result, double Score);

/// <summary>
/// Semantic (L2) response store. The pgvector adapter implements this; the decorator depends only
/// on the seam so it is unit-testable with a substitute. All methods are best-effort — the decorator
/// wraps calls and fails open, so implementations should surface failures as exceptions.
/// </summary>
public interface ISemanticCacheStore
{
    /// <summary>Idempotently provision the extension, table, and vector index. Safe to call on every boot.</summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>Return the single nearest neighbor within the bucket, or null if the bucket is empty.</summary>
    Task<SemanticCacheHit?> FindNearestAsync(
        SemanticBucket bucket,
        ReadOnlyMemory<float> embedding,
        CancellationToken cancellationToken = default);

    /// <summary>Persist an embedding + serialized result under the bucket with the given TTL.</summary>
    Task WriteAsync(
        SemanticBucket bucket,
        ReadOnlyMemory<float> embedding,
        EstimationResult result,
        int ttlSeconds,
        CancellationToken cancellationToken = default);
}
