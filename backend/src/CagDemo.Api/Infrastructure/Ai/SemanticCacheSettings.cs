namespace CagDemo.Infrastructure.Ai;

/// <summary>
/// Configuration for the semantic (L2) response cache. Mirrors the guardrail "log first, block
/// later" discipline via <see cref="ShadowMode"/>: while true, the decorator computes the embedding,
/// looks up the nearest neighbor, and logs it, but ALWAYS calls the LLM and still writes the result
/// — the cache bypass is disabled until <see cref="ShadowMode"/> is false.
/// </summary>
public class SemanticCacheSettings
{
    public const string SectionName = "SemanticCache";

    /// <summary>Master switch. When false the semantic decorator is a pass-through.</summary>
    public bool Enabled { get; init; }

    /// <summary>Calibration mode — compute + look up + log + write, but never bypass the LLM.</summary>
    public bool ShadowMode { get; init; } = true;

    /// <summary>Minimum cosine similarity (0–1) for a neighbor to qualify as a hit. Start conservative.</summary>
    public double SimilarityThreshold { get; init; } = 0.92;

    /// <summary>Row lifetime in the vector store, as a backstop against stale entries.</summary>
    public int TtlSeconds { get; init; } = 3600;

    /// <summary>Embedding model id (OpenAI). 1536-dim; MUST match the pgvector column definition.</summary>
    public string EmbeddingModel { get; init; } = "text-embedding-3-small";

    /// <summary>Npgsql connection string for the pgvector-backed Postgres store.</summary>
    public string ConnectionString { get; init; } = "Host=localhost;Port=5432;Username=cagdemo;Password=cagdemo;Database=cagdemo";
}
